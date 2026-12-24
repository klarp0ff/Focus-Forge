using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    // USD per 1,000,000 tokens. Billing contains no API key or prompt history.
    internal sealed class BillRates {
        public readonly decimal Input,Cached,Output;
        public BillRates(decimal input,decimal cached,decimal output) {
            if(input<=0 || output<=0 || cached<0 || input>1000000m || cached>1000000m || output>1000000m)
                throw new InvalidDataException(Lang.T("Проверьте цены за миллион токенов. Укажите положительные цены входа и выхода.","Check prices per million tokens. Input and output prices must be positive."));
            Input=input; Cached=cached; Output=output;
        }
        internal decimal Price(long input,long cached,long output) {
            return ((input-cached)*Input+cached*Cached+output*Output)/1000000m;
        }
    }

    internal sealed class BillQuote {
        public long Input,Output,MaxInput,MaxOutput;
        public decimal Cost,Reserve;
        public bool Fits,PeakReserve,Web;
        internal BillRates Rate;
    }

    internal sealed class BillUsage {
        public long Input,Cached,Output;
        public decimal Cost,Reserved;
        public bool ProviderCost,Uncertain;
    }

    internal sealed class Billing {
        readonly object gate=new object();
        readonly Dictionary<string,BillRates> custom=new Dictionary<string,BillRates>(StringComparer.Ordinal);
        readonly Func<DateTime> utcNow;
        decimal limit=0.50m, spent, reserved;
        long input,cached,output;
        BillUsage last;
        public Billing():this(()=>DateTime.UtcNow){}
        internal Billing(Func<DateTime> now){utcNow=now;}
        public decimal Limit {
            get {lock(gate)return limit;}
            set {
                if(value<0)throw new InvalidDataException(Lang.T("Лимит сессии не может быть отрицательным.","The session limit cannot be negative."));
                lock(gate)limit=value;
            }
        }
        public decimal Spent {get {lock(gate)return spent;}}
        public decimal Reserved {get {lock(gate)return reserved;}}
        public decimal Remaining {get {lock(gate)return Math.Max(0m,limit-spent-reserved);}}
        public long Input {get {lock(gate)return input;}}
        public long Cached {get {lock(gate)return cached;}}
        public long Output {get {lock(gate)return output;}}
        public BillUsage Last {get {lock(gate)return last;}}
        static string Id(int provider,string model){
            return provider.ToString(CultureInfo.InvariantCulture)+":"+model;
        }
        public bool IsManual(int provider,string model){
            lock(gate)return custom.ContainsKey(Id(provider,model));
        }
        public void SetRates(int provider,string model,decimal input,decimal cached,decimal output) {
            lock(gate)custom[Id(provider,model)]=new BillRates(input,cached,output);
        }
        public void ResetRates(int provider,string model){
            lock(gate)custom.Remove(Id(provider,model));
        }
        // Weekday schedule only. Holiday discounts are not assumed.
        public static bool PeakUtc(DateTime utc){
            return utc.DayOfWeek!=DayOfWeek.Saturday && utc.DayOfWeek!=DayOfWeek.Sunday &&
                ((utc.Hour>=1 && utc.Hour<4)||(utc.Hour>=6 && utc.Hour<10));
        }
        BillRates FindRate(int provider,string model,bool peak) {
            BillRates r;
            if(custom.TryGetValue(Id(provider,model),out r))return r;
            if((provider==0 && model=="gpt-5.4-mini")||(provider==2 && model=="openai/gpt-5.4-mini"))
                return new BillRates(0.75m,0.075m,4.50m);
            if(provider==2 && model=="google/gemini-3.7-flash")
                return new BillRates(0.75m,0.075m,3.75m);
            if(provider==1) {
                decimal scale=peak?1m:0.5m;
                if(model=="deepseek-flash" || model=="deepseek-v4-flash")
                    return new BillRates(0.30m*scale,0.006m*scale,1.20m*scale);
                if(model=="deepseek-pro" || model=="deepseek-v4-pro")
                    return new BillRates(1.32m*scale,0.044m*scale,3.96m*scale);
            }
            return null;
        }
        public BillRates Rates(int provider,string model){
            lock(gate)return FindRate(provider,model,PeakUtc(utcNow()));
        }
        public BillQuote Quote(int provider,string model,string tag,string prompt,int n,int paths=0,int seed=0){
            string payload=Ai.Request(provider,model,tag,prompt,n,paths,seed);
            lock(gate)return Estimate(provider,model,payload,n);
        }
        internal BillQuote QuoteBody(int provider,string model,string payload,int actualNodeCount){
            if(actualNodeCount<1)throw new InvalidDataException(Lang.T("Пустая часть дерева.","Empty tree segment."));
            lock(gate)return Estimate(provider,model,payload,-actualNodeCount);
        }
        BillQuote Estimate(int provider,string model,string payload,int n){
            var rate=FindRate(provider,model,PeakUtc(utcNow()));
            if(rate==null)throw new InvalidDataException(Lang.T("Для этой модели укажите цены за миллион токенов до генерации.","Enter this model's prices per million tokens before generating."));
            var maxRate=FindRate(provider,model,true);
            var json=Plan.Json();
            var data=(Map)json.DeserializeObject(payload);
            string system=(string)((Map)((object[])data["messages"])[0])["content"];
            bool separate=system.StartsWith(Separate.Header,StringComparison.Ordinal);
            string user=(string)((Map)((object[])data["messages"])[1])["content"];
            int bytes=Encoding.UTF8.GetByteCount(payload);
            // Empirical ratios for the current Russian template + JSON schema.
            // The preview is advisory only. Admission uses bytes and the real output cap.
            int fixedBytes=bytes-Encoding.UTF8.GetByteCount(json.Serialize(user))+2;
            // The six repeated schemas in classic mode yield a different byte/token
            // ratio from the longer Russian instructions and single schema in this mode.
            decimal approx=fixedBytes/(separate?5.37m:n>0?4.5m:4.3m);
            foreach(char c in user)approx+=c<128?0.25m:(c>='\u0400' && c<='\u052F'?0.34m:1m);
            var q=new BillQuote {
                Rate=rate, PeakReserve=provider==1 && !custom.ContainsKey(Id(provider,model)),
                Input=(int)Math.Ceiling(approx), Output=n==0?((system.Contains("Создай игровые решения")||system.Contains("Create decisions for an original HOI4 scenario."))?system.Contains("Items")?730:100:500):n<0?125-86*n:separate?125+82*6*n:57+80*6*n,
                MaxInput=bytes+1024, MaxOutput=(int)data[provider==0?"max_completion_tokens":"max_tokens"]
            };
            bool web=data.ContainsKey("plugins")&&provider==2;
            if(web){q.Web=true;q.Input+=1600;q.MaxInput+=16000;}
            q.Cost=rate.Price(q.Input,0,q.Output)+(web?0.005m:0m);
            q.Reserve=maxRate.Price(q.MaxInput,maxRate.Cached>maxRate.Input?q.MaxInput:0,q.MaxOutput)+(web?0.005m:0m);
            q.Fits=q.Reserve>0 && q.Reserve<=limit-spent-reserved;
            return q;
        }
        internal BillQuote QuotePrelude(int provider,string model,string payload){
            lock(gate)return Estimate(provider,model,payload,0);
        }
        internal Receipt BeginPicture(){
            lock(gate){
                if(Remaining<Writer.PictureCap)throw new InvalidDataException(Lang.T("Для портрета недостаточно лимита.","Insufficient budget for the portrait."));
                var q=new BillQuote{Reserve=Writer.PictureCap,Cost=Writer.PicturePrice};
                reserved+=q.Reserve;
                return new Receipt(this,2,q);
            }
        }
        internal Receipt Begin(int provider,string model,string payload,int n){
            lock(gate){
                BillQuote q=Estimate(provider,model,payload,n);
                if(!q.Fits)throw new InvalidDataException(Lang.T("Недостаточно лимита сессии для резерва. Запрос не отправлен.","The session budget cannot cover the required reserve. No request was sent."));
                reserved+=q.Reserve;
                return new Receipt(this,provider,q);
            }
        }
        // A receipt exists only during this dispatch. An ambiguous outcome leaves its
        // reservation unavailable for the rest of the session, without counting it as spent.
        internal sealed class Receipt : IDisposable {
            readonly Billing owner;
            readonly int provider;
            readonly BillQuote quote;
            bool closed;
            public Receipt(Billing owner,int provider,BillQuote quote){
                this.owner=owner;this.provider=provider;this.quote=quote;
            }
            void Close(BillUsage u){
                lock(owner.gate){
                    if(closed)return;
                    closed=true;
                    if(u==null)u=new BillUsage{Uncertain=true,Reserved=quote.Reserve};
                    else owner.reserved-=quote.Reserve;
                    owner.last=u;
                    owner.spent+=u.Cost;
                    owner.input+=u.Input;owner.cached+=u.Cached;owner.output+=u.Output;
                }
            }
            static bool Number(object v,out decimal d) {
                d=0;
                if(!(v is int || v is long || v is decimal || v is double || v is string))return false;
                return decimal.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),NumberStyles.Float,
                    CultureInfo.InvariantCulture,out d) && d>=0 && d<=Int32.MaxValue;
            }
            static bool Tokens(Map data,string key,out long value){
                object raw;decimal d;value=0;
                if(!data.TryGetValue(key,out raw) || !Number(raw,out d) || d!=decimal.Truncate(d))return false;
                value=(long)d;return true;
            }
            static bool Counts(Map data,BillUsage u){
                long input,output,cached=0,misses;
                if(!Tokens(data,"prompt_tokens",out input)||!Tokens(data,"completion_tokens",out output)||input==0)return false;
                object details;
                if(data.ContainsKey("prompt_cache_hit_tokens")){
                    if(!Tokens(data,"prompt_cache_hit_tokens",out cached))return false;
                }else if(data.TryGetValue("prompt_tokens_details",out details) && details is Map && ((Map)details).ContainsKey("cached_tokens")){
                    if(!Tokens((Map)details,"cached_tokens",out cached))return false;
                }else if(data.ContainsKey("prompt_cache_miss_tokens")){
                    if(!Tokens(data,"prompt_cache_miss_tokens",out misses))return false;
                    cached=input-misses;
                }
                if(cached<0 || cached>input)return false;
                if(data.ContainsKey("prompt_cache_miss_tokens") && (!Tokens(data,"prompt_cache_miss_tokens",out misses)||misses+cached!=input))return false;
                u.Input=input;u.Cached=cached;u.Output=output;
                return true;
            }
            internal void Observe(int status,string body){
                bool declined=status==400||status==401||status==402||status==403||status==404||status==413||status==422||status==429;
                Map usage=null;
                try {
                    var root=Plan.Json().DeserializeObject(body) as Map;
                    object raw;
                    if(root!=null && root.TryGetValue("usage",out raw))usage=raw as Map;
                }catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
                if(usage==null){Close(declined?new BillUsage():null);return;}
                var u=new BillUsage();
                bool counted=Counts(usage,u);
                decimal cost;object value;
                if(provider==2 && usage.TryGetValue("cost",out value) && Number(value,out cost)){
                    u.ProviderCost=true;u.Cost=cost;
                }else if(counted&&quote.Rate!=null)u.Cost=quote.Rate.Price(u.Input,u.Cached,u.Output)+(quote.Web?0.005m:0m);
                else {Close(null);return;}
                Close(u);
            }
            public void Dispose(){Close(null);}
        }
    }
}
