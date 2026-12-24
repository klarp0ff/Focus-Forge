using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    // The local client has no API-key parameter and no configurable HTTP destination.
    internal static class Ollama {
        const string Base="http://127.0.0.1:11434/api/";
        static string LocalOnly{get{return Lang.T("Выберите установленную локальную модель Ollama. Облачные модели здесь отключены.","Choose an installed local Ollama model. Cloud models are disabled here.");}}
        static readonly Regex NamePattern=new Regex(@"\A[a-zA-Z0-9][a-zA-Z0-9._-]*(?:/[a-zA-Z0-9][a-zA-Z0-9._-]*){0,2}(?::[a-zA-Z0-9][a-zA-Z0-9._-]*)?\z",RegexOptions.CultureInvariant);
        static readonly Regex CloudName=new Regex(@"(?:^|[-:._/])cloud(?:$|[-:._/])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static bool Valid(string model){return LocalName(model);}
        static bool LocalName(string name){
            return !string.IsNullOrEmpty(name)&&name.Length<=120&&!name.Contains("..")&&NamePattern.IsMatch(name)&&!CloudName.IsMatch(name);
        }
        static string Canonical(string name){return name.IndexOf(':')<0?name+":latest":name;}
        static bool Same(string a,string b){
            return LocalName(a)&&LocalName(b)&&string.Equals(Canonical(a),Canonical(b),StringComparison.OrdinalIgnoreCase);
        }
        static object Get(Map data,string key){
            object value;
            return data!=null && data.TryGetValue(key,out value)?value:null;
        }
        static string Text(Map data,string key){return Get(data,key) as string;}
        static bool Remote(Map data){
            if(data==null)return false;
            foreach(var pair in data){
                string k=pair.Key.Replace("_","").ToLowerInvariant();
                if(k=="remotehost"||k=="remotemodel"||k=="remote"||k=="cloud"||k=="iscloud"||k=="isremote"){
                    object v=pair.Value;
                    if(v!=null && !(v is bool && !(bool)v) && !string.IsNullOrWhiteSpace(v.ToString()))return true;
                }
                if((k=="model"||k=="name"||k=="parentmodel"||k=="family"||k=="format"||k=="provider")
                    && pair.Value is string && CloudName.IsMatch((string)pair.Value))return true;
                if((k=="details"||k=="modelinfo"||k=="metadata")&&Remote(pair.Value as Map))return true;
            }
            string file=Text(data,"modelfile");
            if(!string.IsNullOrEmpty(file) && Regex.IsMatch(file,@"(?im)^\s*(?:REMOTE(?:_HOST|_MODEL)?\s+\S+|FROM\s+(?:https?://\S+|\S*(?:-cloud|:cloud)\b))"))return true;
            return false;
        }
        static bool CanChat(Map data){
            var capabilities=Get(data,"capabilities") as object[];
            return capabilities==null || capabilities.Length==0 || capabilities.Contains("completion") || capabilities.Contains("chat");
        }
        static Map Read(string text){
            Map data=null;
            try{data=Plan.Json().DeserializeObject(text) as Map;}
            catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
            if(data==null)throw new InvalidDataException(Lang.T("Не удалось прочитать JSON. Проверьте, что на порту 11434 запущена Ollama.","Could not read the JSON. Check that Ollama is running on port 11434."));
            return data;
        }
        static InvalidDataException Error(int status,string detail){
            string message;
            if(status>=300&&status<400)message=Lang.T("Ollama запросила перенаправление. Разрешено только подключение к этому компьютеру.","Ollama requested a redirect. Connections are limited to this computer.");
            else if(status==401||status==402||status==403)message=LocalOnly;
            else if(status==404)message=Lang.T("Проверьте выбранную модель и обновите список локальных моделей Ollama.","Check your chosen model and refresh the Ollama model list.");
            else if(status==503||status==429)message=Lang.T("Ollama занята. Завершите другую генерацию и повторите попытку.","Ollama is busy. Finish the other generation and try again.");
            else if(Regex.IsMatch(detail??"",@"(?i)memory|allocat|VRAM|out of ram"))message=Lang.T("Ollama не хватило памяти. Закройте лишние приложения или выберите меньшую локальную модель.","Ollama ran out of memory. Close unused apps or select a smaller local model.");
            else if(status==413||Regex.IsMatch(detail??"",@"(?i)context|too long|too large"))message=Lang.T("Запрос превышает доступный контекст Ollama. Сократите запрос или выберите модель с большим контекстом.","The request exceeds the available Ollama context. Shorten it or choose a model with a larger context.");
            else if(status==400||status==422)message=Lang.T("Ollama не приняла запрос. Проверьте поддержку генерации JSON выбранной моделью.","Ollama rejected the request. Check that the selected model supports JSON.");
            else message=Lang.T("Не удалось выполнить запрос к локальной Ollama. Проверьте, что модель запускается на этом компьютере.","The local Ollama request failed. Check that the model runs on this computer.");
            return new InvalidDataException(status>=300?"Ollama HTTP "+status+". "+message:message);
        }
        static async Task<Map> Call(string action,object body,CancellationToken ct,HttpMessageHandler test){
            ct.ThrowIfCancellationRequested();
            bool chat=action=="chat";
            try{
                using(var client=new HttpClient(test??new HttpClientHandler{
                    AllowAutoRedirect=false,UseProxy=false,UseCookies=false,UseDefaultCredentials=false
                },test==null){Timeout=chat?TimeSpan.FromMinutes(15):TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=4194304})
                using(var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,Base+action)){
                    if(body!=null)request.Content=new StringContent(Plan.Json().Serialize(body),Encoding.UTF8,"application/json");
                    using(var result=await client.SendAsync(request,ct).ConfigureAwait(false)){
                        ct.ThrowIfCancellationRequested();
                        string raw=result.Content==null?"":await result.Content.ReadAsStringAsync().ConfigureAwait(false);
                        int status=(int)result.StatusCode;
                        if(!result.IsSuccessStatusCode)throw Error(status,raw);
                        var data=Read(raw);
                        if(data.ContainsKey("error"))throw Error(status,Text(data,"error"));
                        if(Remote(data))throw new InvalidDataException(LocalOnly);
                        ct.ThrowIfCancellationRequested();
                        return data;
                    }
                }
            }catch(OperationCanceledException){
                if(ct.IsCancellationRequested)throw;
                throw new InvalidDataException(chat?Lang.T("Локальная модель не ответила за 15 минут. Попробуйте меньшую модель или более короткий запрос.","The local model did not respond within 15 minutes. Try a smaller model or a shorter prompt."):Lang.T("Ollama не ответила за 15 секунд. Проверьте локальный сервер.","Ollama did not respond within 15 seconds. Check the local server."));
            }catch(HttpRequestException){
                ct.ThrowIfCancellationRequested();
                throw new InvalidDataException(Lang.T("Нет связи с Ollama на 127.0.0.1:11434. Запустите Ollama и обновите список моделей.","Cannot connect to Ollama at 127.0.0.1:11434. Start Ollama and refresh the model list."));
            }
        }
        public static async Task<string[]> Models(CancellationToken ct,HttpMessageHandler test=null){
            Map data=await Call("tags",null,ct,test).ConfigureAwait(false);
            var items=Get(data,"models") as object[];
            if(items==null)throw new InvalidDataException(Lang.T("В ответе Ollama нет списка моделей.","Ollama did not return a model list."));
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var denied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names=new List<string>();
            foreach(var item in items){
                var row=item as Map;
                string name=Text(row,"name")??Text(row,"model");
                if(!LocalName(name))continue;
                string id=Canonical(name);
                if(Remote(row)){denied.Add(id);continue;}
                if(CanChat(row)&&seen.Add(id))names.Add(name);
            }
            return names.Where(name=>!denied.Contains(Canonical(name))).ToArray();
        }
        // Verify exactly the requested tag once, before the first prompt of a project.
        // /api/show also rejects aliases whose metadata points to a hosted model.
        public static async Task Verify(string model,CancellationToken ct,HttpMessageHandler test=null){
            ct.ThrowIfCancellationRequested();
            if(!LocalName(model))throw new InvalidDataException(LocalOnly);
            var installed=await Models(ct,test).ConfigureAwait(false);
            if(!installed.Any(name=>Same(name,model)))throw new InvalidDataException(Lang.T("Выбранной модели нет среди локальных текстовых моделей Ollama. Обновите список и выберите установленную модель.","This model was not found among local Ollama text models. Refresh the list and choose an installed model."));
            Map metadata=await Call("show",new{model=model},ct,test).ConfigureAwait(false);
            if(metadata.Count==0)throw new InvalidDataException(Lang.T("Не удалось проверить локальную модель Ollama.","Could not verify the local Ollama model."));
            if(!CanChat(metadata))throw new InvalidDataException(Lang.T("Выбранная модель Ollama не поддерживает генерацию текста.","The selected Ollama model does not support text generation."));
        }
        static int Tokens(Map data,string key){
            object n=Get(data,key);
            return n is int && (int)n>0?(int)n:0;
        }
        public static async Task<string> Chat(string payload,CancellationToken ct,HttpMessageHandler test=null){
            ct.ThrowIfCancellationRequested();
            var src=Read(payload);
            string model=Text(src,"model");
            if(!LocalName(model)||Remote(src))throw new InvalidDataException(LocalOnly);
            var input=Get(src,"messages") as object[];
            if(input==null||input.Length==0)throw new InvalidDataException(Lang.T("Отсутствует запрос к Ollama.","Missing Ollama request."));
            var messages=new List<object>();
            int bytes=0;
            foreach(var row in input){
                string role=Text(row as Map,"role"),content=Text(row as Map,"content");
                if((role!="system"&&role!="user"&&role!="assistant")||content==null)
                    throw new InvalidDataException(Lang.T("Проверьте формат сообщений для Ollama.","Check the Ollama message format."));
                messages.Add(new{role=role,content=content});
                bytes+=Encoding.UTF8.GetByteCount(content);
            }
            object format="json";
            var rf=Get(src,"response_format") as Map;
            if(Text(rf,"type")=="json_schema"){
                format=Get(Get(rf,"json_schema") as Map,"schema") as Map;
                if(format==null)throw new InvalidDataException(Lang.T("Для Ollama не задана схема JSON.","No JSON schema was specified for Ollama."));
            }
            int output=Tokens(src,"max_completion_tokens");
            if(output==0)output=Tokens(src,"max_tokens");
            output=output>0?Math.Min(output,24576):8192;
            int need=bytes/3+output+1024;
            int context=need<=12288?12288:need<=16384?16384:32768;
            var body=new{model=model,messages=messages,format=format,stream=false,think=false,truncate=false,
                options=new{num_predict=output,num_ctx=context,temperature=0.25}};
            var result=await Call("chat",body,ct,test).ConfigureAwait(false);
            if(result.ContainsKey("model")&&!Same(Text(result,"model"),model))
                throw new InvalidDataException(Lang.T("Ollama ответила от имени другой модели. Обновите список моделей.","Ollama replied using a different model. Refresh the model list."));
            if(!object.Equals(Get(result,"done"),true))throw new InvalidDataException(Lang.T("Ollama вернула незавершённый ответ. Попробуйте уменьшить дерево.","Ollama returned an incomplete response. Try a smaller tree."));
            var message=Get(result,"message") as Map;
            string text=Text(message,"content");
            string reason=Text(result,"done_reason")??"stop";
            if(reason!="length"&&(string.IsNullOrWhiteSpace(text)||(message.ContainsKey("role")&&Text(message,"role")!="assistant")))
                throw new InvalidDataException(Lang.T("Локальная модель не вернула текст. Выберите текстовую модель с поддержкой JSON.","The local model returned no text. Select a text model with JSON support."));
            int prompt=Tokens(result,"prompt_eval_count"),completion=Tokens(result,"eval_count");
            int cached=Math.Min(prompt,Tokens(result,"prompt_eval_cached_count"));
            return Plan.Json().Serialize(new{
                choices=new[]{new{finish_reason=reason,message=new{role="assistant",content=text??""}}},
                usage=new{prompt_tokens=prompt,completion_tokens=completion,prompt_tokens_details=new{cached_tokens=cached}}
            });
        }
    }
}
