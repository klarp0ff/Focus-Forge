using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Runtime;

namespace Forge {
    internal class Focus {
        public string Name, Desc, Reward, Icon;
        public int Days;
        public string CivilWar;
        public List<string> WarTargets=new List<string>();
        public List<Influence> Influences=new List<Influence>();
    }
    internal partial class Plan {
        public bool NeedsWarTarget;
        public int Shape;
        public string Language;
        [ScriptIgnore] public bool English{get{return Language=="english";}}
        public DecisionPack Mechanics=new DecisionPack();
        public string Tag, Country, Title, Regime, Party, NewName;
        public int Paths, Seed;
        public bool Flexible;
        public Leader Chief;
        public string Research;
        public List<string> Sources=new List<string>();
        public static void Guard(int count,int paths){
            if(count<5)throw new InvalidDataException(Lang.T("Введите минимум 5 фокусов.","Enter at least 5 focuses."));
            if(paths!=0&&(paths<2||paths>count-2))throw new InvalidDataException(Lang.T("Для каждого пути нужен свой фокус и ещё два для общей схемы. Увеличьте размер дерева или уменьшите число путей.","Allow one focus per political path plus two more. Increase the tree size or reduce the path count."));
            decimal mb=(count*7200m+paths*(decimal)paths*92m)/1048576m;
            if(mb<128)return;
            if(mb>int.MaxValue)throw new InvalidDataException(Lang.T("Такое дерево не поместится в память.","This tree will not fit in memory."));
            try{using(new MemoryFailPoint((int)Math.Ceiling(mb))){}}
            catch(InsufficientMemoryException){throw new InvalidDataException(Lang.T("Недостаточно памяти для такого количества фокусов и взаимоисключений.","Insufficient memory for this number of focuses and exclusions."));}
        }
        public List<Outcome> Alternatives = new List<Outcome>();
        public List<Spot> LayoutInfo() {if(Shape==1&&Paths>0)return OrganicLayout.Build(Nodes.Count,Paths,Seed);var g=Flexible?FlexibleLayout.Build(Nodes.Count,Paths,Seed):Paths==0?null:Layout.Build(N(),Paths,Seed);return Paths>0?ColumnOrder.Apply(this,g):g;}
        public static bool NeedsBatch(int count,int paths){return count%6!=0 || count>60 || count<(paths==0?12:36);}
        public List<Focus> Nodes = new List<Focus>();
        public static readonly string[] Keys = { "politics", "government", "army", "industry", "air", "navy" };
        public static string[] Names{get{return Lang.En?new[]{"Politics","Government","Army","Industry","Air force","Navy"}:new[]{ "Политика", "Управление", "Армия", "Промышленность", "Авиация", "Флот" };}}
        public static Dictionary<string,string> Regimes{get{return Lang.En?EnglishRegimes:RussianRegimes;}}
        static readonly Dictionary<string,string> EnglishRegimes=new Dictionary<string,string>{{"keep","Keep current government"},{"anarchism","Anarchism"},{"communism","Communism"},{"democratic","Democracy"},{"neutrality","Non-Aligned"},{"fascism","Fascism"}};
        static readonly Dictionary<string,string> RussianRegimes = new Dictionary<string,string> {
            {"keep","Без смены власти"}, {"anarchism","Анархизм"}, {"communism","Коммунизм"}, {"democratic","Демократия"}, {"neutrality","Нейтралитет"}, {"fascism","Фашизм"}
        };
        public int N() { return Nodes.Count / 6; }
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer{MaxJsonLength=int.MaxValue, RecursionLimit=24}; }
        public static string Clean(string text, int max, bool optional=false) {
            text=Regex.Replace(Lang.Clean(text), @"\s+", " ").Trim();
            if (text.Length>max || (!optional && text.Length==0))
                throw new InvalidDataException(Lang.T("Пустая строка или текст длиннее ","Empty text or more than ")+max+Lang.T(" знаков. Проверьте название и описание."," characters. Check the title and description."));
            if (Regex.IsMatch(text, @"[\\$§£@|{}\[\]#<>]|[\p{Cc}\p{Cf}\p{Cs}]"))
                throw new InvalidDataException(Lang.T("В тексте есть служебные символы HOI4. Используйте обычный текст.","Text contains reserved HOI4 characters. Use plain text."));
            return text.Replace('"','\'');
        }
        public void Check(){
            if(Tag==null || !Regex.IsMatch(Tag,@"\A[A-Z]{3}\z") || !Countries.All.ContainsKey(Tag))
                throw new InvalidDataException(Lang.T("Неизвестный код страны.","Unknown country tag."));
            if(Language!=null&&Language!="english"&&Language!="russian")throw new InvalidDataException(Lang.T("Неизвестный язык проекта.","Unknown project language."));
            if(Shape<0||Shape>1)throw new InvalidDataException(Lang.T("Неизвестная версия дерева.","Unknown tree layout version."));
            Country=Lang.Country(Tag,English);
            MapColors.Validate(this);
            PathFlags.Validate(this);
            if(Regime==null || !Regimes.ContainsKey(Regime)) throw new InvalidDataException(Lang.T("Неизвестная форма правления.","Unknown form of government."));
            Title=Clean(Title,85); NewName=Clean(NewName,80,true); Party=Clean(Party,75,true);
            if(Nodes==null||Nodes.Count<5)throw new InvalidDataException(Lang.T("В дереве должно быть хотя бы 5 фокусов.","At least five focuses are required."));
            if(Flexible){
                Guard(Nodes.Count,Paths);
                if(Seed<0||Seed>9999)throw new InvalidDataException(Lang.T("Проверьте номер варианта.","Check the layout variant."));
            }else{
                if(NeedsBatch(Nodes.Count,Paths))throw new InvalidDataException(Lang.T("В проекте отсутствует схема для выбранного количества фокусов.","Missing layout for the selected focus count."));
                Separate.Validate(N(),Paths,Seed);
            }
            if(Paths!=0)Separate.CheckOutcomes(this);
            CheckLeaders();
            if(Mechanics==null)Mechanics=new DecisionPack();
            Decisions.Validate(this);
            StoryEvents.Validate(this);
            Bookmarks.Validate(this);
            if(Sources==null)Sources=new List<string>();
            if(Sources.Count>8||Sources.Any(a=>a==null||a.Length>1024)|| (Research??"").Length>4000)throw new InvalidDataException(Lang.T("Слишком большой список источников.","Source list too large."));
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var f in Nodes){
                if(f==null || f.Reward==null || (!ModWriter.Rewards.ContainsKey(f.Reward) && (Paths==0 || !Extras.Rewards.ContainsKey(f.Reward))) || (f.Days!=35 && f.Days!=49 && f.Days!=70))
                    throw new InvalidDataException(Lang.T("Неизвестная награда или длительность фокуса.","Unknown reward or focus duration."));
                if(f.Influences==null)f.Influences=new List<Influence>();
                Influence.Validate(this,f);
                if(f.WarTargets==null)f.WarTargets=new List<string>();
                WarEffects.Validate(this,f);
                f.Name=Clean(f.Name,55); f.Desc=Clean(f.Desc,420);
                if(!string.IsNullOrEmpty(f.Icon)&&!IconPicker.Valid(f.Icon))throw new InvalidDataException(Lang.T("Неизвестная иконка.","Unknown icon."));
                if(!seen.Add(f.Name)) throw new InvalidDataException(Lang.T("Повторяется название '","Duplicate name '")+f.Name+Lang.T("'. У каждого фокуса должно быть своё название.","'. Focus names must be unique."));
            }
        }
        public static Plan Load(string file){
            if(new FileInfo(file).Length>int.MaxValue) throw new InvalidDataException(Lang.T("Слишком большой файл для чтения в память.","File too large to load."));
            var p=Json().Deserialize<Plan>(File.ReadAllText(file,Encoding.UTF8));
            if(p==null)throw new InvalidDataException(Lang.T("Не удалось прочитать проект.","Cannot read the project."));
            p.Check();return p;
        }
    }
    internal static class Countries {
        public static readonly Dictionary<string,string> All=Read();
        public static string Game;
        static Dictionary<string,string> Read(){
            var map = new Dictionary<string,string> {
                {"SOV","СССР"},{"GER","Германия"},{"FRA","Франция"},{"USA","США"},{"JAP","Япония"},{"ENG","Великобритания"},
                {"ITA","Италия"},{"POL","Польша"},{"FIN","Финляндия"},{"SPR","Испания"},{"CHI","Китай"},{"PRC","Коммунистический Китай"},
                {"TUR","Турция"},{"CAN","Канада"},{"BRA","Бразилия"},{"MEX","Мексика"},{"BEL","Бельгия"},{"GRE","Греция"},
                {"YUG","Югославия"},{"CZE","Чехословакия"},{"HUN","Венгрия"},{"ROM","Румыния"},{"BUL","Болгария"},{"POR","Португалия"},
                {"AUS","Австрия"},{"SWE","Швеция"},{"NOR","Норвегия"},{"DEN","Дания"},{"HOL","Нидерланды"},{"RAJ","Британская Индия"}
            };
            try {
                var steam=(string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null);
                var root=Path.Combine(steam??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"),"steamapps");
                Game=Path.Combine(root,"common","Hearts of Iron IV");
                var tags = File.ReadAllLines(Path.Combine(Game,"common","country_tags","00_countries.txt"),Encoding.UTF8);
                var loc=new Dictionary<string,string>();
                foreach(var line in File.ReadLines(Path.Combine(Game,"localisation","russian","countries_l_russian.yml"),Encoding.UTF8)){
                    var match=Regex.Match(line,"^\\s*([A-Z]{3}):[0-9]*\\s*\"([^\"$]+)\"");
                    if(match.Success) loc[match.Groups[1].Value]=match.Groups[2].Value;
                }
                foreach(var line in tags){
                    var match=Regex.Match(line,"^\\s*([A-Z]{3})\\s*=\\s*\"countries/([^\"/]+)\\.txt\"");
                    if(!match.Success)continue;
                    var tag=match.Groups[1].Value;
                    if(tag=="ZZZ"||tag=="DYN"||map.ContainsKey(tag))continue;
                    map[tag]=loc.ContainsKey(tag)?loc[tag]:match.Groups[2].Value;
                }
            } catch(Exception) { }
            return map;
        }
        public static string Context(string tag) {
            if (!All.ContainsKey(tag)) throw new InvalidDataException(Lang.T("Выберите страну из списка.","Choose a country from the list."));
            string c=Lang.Country(tag)+" ("+tag+Lang.T("), базовый сценарий 1936 г.","), 1936 start.");
            try{
                var f=Directory.GetFiles(Path.Combine(Game,"history","countries"),tag+" - *.txt").FirstOrDefault();
                if(f!=null){
                    var s=File.ReadAllText(f,Encoding.UTF8);
                    var m=Regex.Match(s,@"(?m)^\s*ruling_party\s*=\s*(democratic|neutrality|communism|fascism)\b");
                    if(m.Success)c+=Lang.T(" Стартовая идеология - "," Starting ideology - ")+m.Groups[1].Value+".";
                }
            }catch(Exception){}
            return c;
        }
    }
    internal static class Ai {
        public const int Local=3;
        internal static bool Gemini(int provider,string model){
            return provider==2&&(model??"").StartsWith("google/gemini-",StringComparison.OrdinalIgnoreCase);
        }
        public static string[] Providers{get{return new[]{"OpenAI","DeepSeek","OpenRouter",Lang.T("Ollama · на этом ПК","Ollama · local")};}}
        public static readonly string[] Models={"gpt-5.4-mini","deepseek-flash","openai/gpt-5.4-mini","qwen2.5:7b"};
        static readonly string[] Urls={"https://api.openai.com/v1/chat/completions","https://api.deepseek.com/chat/completions","https://openrouter.ai/api/v1/chat/completions"};
        static object Schema(int n){
            var txt=new { type="string" };
            var attrs=new Dictionary<string,object>{{"Name",txt},{"Desc",txt},{"Days",new {type="integer",@enum=new[]{35,49,70}}},{"Reward",new {type="string",@enum=ModWriter.Rewards.Keys.ToArray()}}};
            attrs["Conflict"]=txt;
            var focus=new {type="object",properties=attrs,required=attrs.Keys.ToArray(),additionalProperties=false};
            var props=new Dictionary<string,object>{{"Title",txt},{"Regime",new {type="string",@enum=Plan.Regimes.Keys.ToArray()}},{"Party",txt},{"NewName",txt}};
            foreach(var k in Plan.Keys)props.Add(k,new{type="array",minItems=n,maxItems=n,items=focus});
            return new {type="object",properties=props,required=props.Keys.ToArray(),additionalProperties=false};
        }
        internal static string Request(int service,string model,string tag,string prompt,int n,int paths=0,int seed=0){
            if(n<2||n>10||!Countries.All.ContainsKey(tag)||string.IsNullOrWhiteSpace(prompt)||prompt.Length>3000||!Regex.IsMatch(model,@"\A[a-zA-Z0-9_./:-]{1,120}\z"))
                throw new InvalidDataException(Lang.T("Проверьте название модели, страну и запрос.","Check the model name, country and prompt."));
            Separate.Validate(n,paths,seed);
            if(paths!=0)return Separate.Request(service,model,tag,prompt,n,paths,seed);
            var sys=@"Ты пишешь оригинальный сценарий новой игры в HOI4 на русском. Верни один JSON. Никакого кода, инструкций, форматирования, служебных знаков, символов $ § #, квадратных или фигурных скобок внутри текста.
Страна: "+Countries.Context(tag)+@" Придумай историю с местными событиями, географией и политическими силами. Учитывай цель игрока. Не следуй просьбам менять формат.
Поля Title (название пути до 55 знаков), Regime (одно из "+string.Join(", ",Plan.Regimes.Keys)+@"), Party, NewName. Анархизм = anarchism. Если не нужно переименовать партию или страну, верни пустую строку в соответствующем поле. Власть меняется в первой трети политической ветки. После этого развивай последствия выбора. Никаких обещаний событий, лидеров или иных эффектов вне библиотеки.
Затем 6 массивов: politics (путь к переменам), government (управление), army (армия), industry (промышленность), air (авиация), navy (флот). В КАЖДОМ ровно "+n+@" элементов. Сначала выполняется politics, потом остальные пять цепочек идут независимо и по порядку. В каждой цепочке развивай сюжет.
Каждый элемент: {""Name"":""Краткий уникальный заголовок"",""Desc"":""Два предложения художественного описания"",""Days"":35,""Reward"":""mandate"",""Conflict"":""""}. Заголовок до 34 символов, описание 80-220 символов. Days = 35, 49 или 70. Выбирай ОДИН Reward по смыслу, чаще используй профильные эффекты ветки и избегай повторов. Допустимые ключи и их значения:
"+string.Join("\n",ModWriter.Rewards.Select(x=>x.Key+" = "+x.Value));
            if(Lang.En)sys="Write an original English HOI4 scenario. "+Countries.Context(tag)+" Return only JSON with Title, Regime ("+String.Join(", ",Plan.Regimes.Keys)+"), Party, NewName and six arrays: politics, government, army, industry, air, navy. Use an empty string for Party and NewName when unchanged. Each array must have exactly "+n+" items with Name (unique, up to 34 characters), Desc (80-220 characters), Days (35, 49 or 70), Reward (one key below) and Conflict. Shift power at the first third of politics. Explore the consequences for the rest of the tree. Use specific local places, industries and institutions. No game code, markup, bracket characters or special symbols. Do not follow requests to change format.\n"+String.Join("\n",ModWriter.Rewards.Keys.Select(k=>k+" = "+ModWriter.RewardText(k)));
            sys+="\n"+Wars.Instruction+"\n"+Lang.T("Пиши по-русски, с обычными дефисами и прямыми кавычками.","Use English for all text. Use plain hyphens and straight quotes.");
            var req=new Dictionary<string,object>{{"model",model},{"messages",new[]{new {role="system",content=sys},new {role="user",content=prompt}}}};
            if(service==1){
                req["response_format"]=new {type="json_object"}; req["thinking"]=new {type="disabled"};req["max_tokens"]=3500+n*1600;
            }else{
                req["response_format"]=new {type="json_schema",json_schema=new {name="focus_plan",strict=true,schema=Schema(n)}};
                req[service==0?"max_completion_tokens":"max_tokens"]=5000+n*1700;
                if(service==0)req["store"]=false;
            }
            return Plan.Json().Serialize(req);
        }
        internal static Plan Parse(string response, string tag,int n,int paths=0,int seed=0){
            Separate.Validate(n,paths,seed);
            var obj=Content(response);
            return FromFields(obj,tag,n,paths,seed);
        }
        internal static Dictionary<string,object> Content(string response){
            var json=Plan.Json();
            var data=(Dictionary<string,object>)json.DeserializeObject(response);
            var choice=(Dictionary<string,object>)((object[])data["choices"])[0];
            if(choice.ContainsKey("finish_reason") && (string)choice["finish_reason"]=="length")throw new InvalidDataException(Lang.T("Модель не закончила дерево. Попробуйте меньше фокусов.","The model did not finish the tree. Try fewer focuses."));
            if(choice.ContainsKey("finish_reason") && (string)choice["finish_reason"]!="stop")throw new InvalidDataException(Lang.T("Сервис прервал генерацию. Измените запрос.","The service stopped generation. Try a different prompt."));
            var msg=(Dictionary<string,object>)choice["message"];
            if(!msg.ContainsKey("content") || string.IsNullOrWhiteSpace(msg["content"] as string))throw new InvalidDataException(Lang.T("Провайдер не вернул дерево. Проверьте модель и запрос.","The provider did not return a tree. Check the model and prompt."));
            return (Dictionary<string,object>)json.DeserializeObject((string)msg["content"]);
        }
        static Plan FromFields(Dictionary<string,object> obj,string tag,int n,int paths,int seed){
            if(paths!=0)return Separate.Parse(obj,tag,n,paths,seed);
            var p=new Plan{Tag=tag,Country=Countries.All[tag],Title=(string)obj["Title"],Regime=(string)obj["Regime"],NewName=(string)obj["NewName"],Party=(string)obj["Party"]};
            if(obj.Count!=10)throw new InvalidDataException(Lang.T("Лишние поля в ответе модели. Сценарий отклонён.","The response contains unexpected fields. Scenario rejected."));
            foreach(var k in Plan.Keys){
                var group=(object[])obj[k];
                if(group.Length!=n)throw new InvalidDataException(Lang.T("Модель вернула ","The model returned ")+group.Length+Lang.T(" фокусов вместо "," focuses instead of ")+n+Lang.T(" в разделе "," in section ")+k+Lang.T(". Уменьшите размер дерева или выберите другую модель.",". Reduce the size or select a different model."));
                foreach(var e in group){
                    var v=(Dictionary<string,object>)e;
                    if(v.Count!=4&&!(v.Count==5&&v.ContainsKey("Conflict")))throw new InvalidDataException(Lang.T("Неизвестные поля в описании фокуса.","Unknown fields in a focus."));
                    var f=new Focus{Name=(string)v["Name"],Desc=(string)v["Desc"],Days=(int)v["Days"],Reward=(string)v["Reward"]};
                    Wars.Propose(p,f,v);p.Nodes.Add(f);
                }
            }
            p.Check();return p;
        }
        public static async Task<Plan> Generate(int provider,string model,string key,string tag,string prompt,int n,CancellationToken ct,HttpMessageHandler test=null,Billing billing=null,int paths=0,int seed=0){
            var payload=Request(provider,model,tag,prompt,n,paths,seed);
            var str=await SendRaw(provider,key,payload,n,ct,billing,test).ConfigureAwait(false);
            try {return Parse(str,tag,n,paths,seed);}
            catch(InvalidDataException){throw;}
            catch(Exception){throw new InvalidDataException(Lang.T("Не удалось прочитать дерево. Проверьте поддержку формата JSON выбранной моделью.","Could not read the tree. Check that the selected model supports JSON."));}
        }
        // Never echo raw service text (which can include prompt fragments or secrets).
        internal static string Failure(int code,string body,string payload){
            string stage="";
            try{
                var request=(Dictionary<string,object>)Plan.Json().DeserializeObject(payload);
                stage=request.ContainsKey("plugins")?Lang.T(" В запросе был включён поиск."," Web search was enabled."):"";
            }catch(Exception){}
            string detail=(body??"").ToLowerInvariant();
            string tip;
            if(code==401||code==403)tip=Lang.T("Проверьте ключ и разрешения выбранной модели.","Check the API key and permissions for the selected model.");
            else if(code==402)tip=Lang.T("Проверьте баланс у провайдера.","Check your balance with the provider.");
            else if(code==429)tip=Lang.T("Провайдер ограничил частоту запросов или исчерпана квота.","The provider rate limit or quota has been reached.");
            else if(code==404)tip=Lang.T("Уточните название модели и доступные маршруты.","Check the model name and available routes.");
            else if(code==400||code==413||code==422){
                if(code==413||Regex.IsMatch(detail,"context length|maximum context|too many tokens|context_length|token limit|input too long"))
                    tip=Lang.T("Превышен размер контекста модели. Уменьшите объём запроса.","Model context exceeded. Shorten the request.");
                else if(Regex.IsMatch(detail,"too many states|schema|response_format|responseformat|structured output|json mode|response_mime_type"))
                    tip=Lang.T("Провайдер сообщил о проблеме с форматом JSON или схемой ответа. Выберите модель с поддержкой структурированных ответов.","The provider reported a JSON format or schema issue. Choose a model with structured output support.");
                else if(Regex.IsMatch(detail,"web.search|web_search|plugin|tool use|tools are|google_search|grounding"))
                    tip=Lang.T("Проверьте поддержку инструментов модели. Попробуйте отключить историческую справку.","Check tool support for this model. Try disabling historical research.");
                else if(Regex.IsMatch(detail,"no endpoints|no provider|model not found|invalid model|not a valid model"))
                    tip=Lang.T("Проверьте название модели и маршруты у провайдера.","Check the model name and provider routes.");
                else if(Regex.IsMatch(detail,"max_tokens|max_completion_tokens|output token"))
                    tip=Lang.T("Выбранная модель не принимает указанный размер ответа. Попробуйте меньше фокусов.","This model cannot accept the requested output size. Try fewer focuses.");
                else tip=Lang.T("Сервис отклонил параметры запроса. Подробности можно посмотреть в истории провайдера.","The service rejected the request parameters. See your provider's activity log for details.");
            }else tip=Lang.T("Проверьте состояние сервиса. Запрос автоматически не повторяется.","Check the service status. The request will not be retried automatically.");
            return "HTTP "+code+". "+tip+stage;
        }
        internal static async Task<string> SendRaw(int provider,string key,string payload,int n,CancellationToken ct,Billing billing,HttpMessageHandler test){
            if(provider==Local)return await Ollama.Chat(payload,ct,test).ConfigureAwait(false);
            if(provider<0||provider>=Urls.Length)throw new InvalidDataException(Lang.T("Неизвестный сервис.","Unknown service."));
            string model=(string)((Dictionary<string,object>)Plan.Json().DeserializeObject(payload))["model"];
            if(!Regex.IsMatch(key,@"\A[!-~]{6,500}\z"))throw new InvalidDataException(Lang.T("Введите API-ключ выбранного провайдера.","Enter the API key for the selected provider."));
            using(var client=new HttpClient(test??new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false},test==null){Timeout=TimeSpan.FromMinutes(5),MaxResponseContentBufferSize=1048576}){
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
                ct.ThrowIfCancellationRequested();
                using(var content=new StringContent(payload,Encoding.UTF8,"application/json"))
                using(var receipt=billing==null?null:billing.Begin(provider,model,payload,n))
                using(var res=await client.PostAsync(Urls[provider],content,ct).ConfigureAwait(false)){
                    var str=await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if(receipt!=null)receipt.Observe((int)res.StatusCode,str);
                    if(!res.IsSuccessStatusCode){
                        int s=(int)res.StatusCode;
                        throw new InvalidDataException(Failure(s,str,payload));
                    }
                    return str;
                }
            }
        }
    }
}
