using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Forge {
    internal static partial class PortraitSearch {
        static readonly Regex Unsuitable=new Regex(@"(?i)\b(?:anime|manga|cosplay|comic|fictional|fantasy|fanart|fan art|video game|game screenshot|fiction|nude|nudes|nudity|naked|erotic|pornographic|hentai|NSFW|фанарт|аниме|вымышленный|манга|ню)\b|обнаж|эротик");
        static string MediaTerm(string term,bool flag){
            term=Regex.Replace(term??"",@"\s+"," ").Trim();
            if(flag)term=Regex.Replace(term,@"(?i)^(?:flag(?: of)? |флаг )| flag$","").Trim();
            if(term.Length<2||term.Length>100||!Regex.IsMatch(term,@"\A[\p{L}\d][\p{L}\p{M}0-9 .,'()\-]+\z")||
                Unsuitable.IsMatch(term)||Regex.IsMatch(term,@"(?i)(?:www\.|https?|\.com\b|\.org\b|sk-[a-z0-9])"))
                throw new InvalidDataException(Lang.T("Укажите историческое название страны, места или события. Для вымышленных символов используйте свой файл.","Enter a historical country, place or event. For fictional symbols, choose your own file."));
            return term;
        }
        static string MediaUrl(string term,bool flag,bool alternate,bool prefix){
            string filter;
            if(prefix){
                string text=Regex.Replace(term,@"\b[12]\d{3}s?\b","").Trim();
                if(text.Length<2)text=term;
                string start=flag?"Flag of "+text:Char.ToUpperInvariant(text[0])+text.Substring(1);
                filter="generator=allpages&gapnamespace=6&gaplimit=20&gapfilterredir=nonredirects&gapprefix="+Uri.EscapeDataString(start);
            }else if(flag&&!alternate){
                string title=Regex.Replace(term,@"(?i)^the ","");
                string[] files={"Flag of "+title,"Flag of the "+title,"Flag of "+title+" (1936)",title+" flag"};
                filter="titles="+Uri.EscapeDataString(String.Join("|",files.Select(f=>"File:"+f+".svg")));
            }else{
                var words=term.Split(' ').Where(w=>!Regex.IsMatch(w,@"(?i)^(?:the|in|of|a|an|and|photo|photograph|historical|photographs|archive|vintage|black|white|[12]\d{3}s?)$")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string phrase=words.Length<1?term:alternate&&words.Length>2?words[0]+" "+words[words.Length-1]:String.Join(" ",words.Take(4));
                string what=flag?"intitle:Flag "+term+" filetype:drawing":phrase+(alternate?"":" 1930s")+" photograph filetype:bitmap";
                filter="generator=search&gsrnamespace=6&gsrlimit=15&gsrsearch="+Uri.EscapeDataString(what);
            }
            return Api+"?action=query&format=json&formatversion=2&"+(prefix?"":"redirects=1&")+filter+
                "&prop=imageinfo&iiprop=url%7Cmime%7Cextmetadata&iiurlwidth=960&iiextmetadatalanguage=en"+
                "&iiextmetadatafilter=LicenseShortName%7CLicense%7CLicenseUrl%7CCopyrighted%7CAttributionRequired%7CArtist%7CImageDescription%7CCategories";
        }
        static PortraitCandidate MediaEntry(Map page,bool flag,string[] words,bool exact){
            if(page==null||page.ContainsKey("missing"))return null;
            string id=Convert.ToString(Value(page,"pageid"),System.Globalization.CultureInfo.InvariantCulture);
            if(!Regex.IsMatch(id,@"\A[1-9][0-9]{0,15}\z"))return null;
            string title=Plain(Value(page,"title") as string,280);
            if(!Regex.IsMatch(title,flag?@"\AFile:.+\.(?:png|jpe?g|svg)\z":@"\AFile:.+\.(?:png|jpe?g)\z",RegexOptions.IgnoreCase))return null;
            var array=Value(page,"imageinfo") as object[];
            if(array==null||array.Length!=1)return null;
            var item=array[0] as Map;
            string mime=Value(item,"mime") as string;
            if(mime!="image/png"&&mime!="image/jpeg"&&!(flag&&mime=="image/svg+xml"))return null;
            string url=Value(item,"thumburl") as string;
            if(url==null)return null;
            url=Regex.Replace(url,@"\?utm_source=commons\.wikimedia\.org&utm_campaign=imageinfo&utm_content=thumbnail(?:_unscaled)?\z","");
            if(!ValidThumb(url))return null;
            var metadata=Value(item,"extmetadata") as Map;
            string license=License(metadata);
            if(license==null)return null;
            string info=title+" "+Metadata(metadata,"ImageDescription",720)+" "+Metadata(metadata,"Categories",2700);
            if(Unsuitable.IsMatch(info))return null;
            if(flag){
                if(!Regex.IsMatch(title,@"(?i)\b(?:flag|флаг|drapeau|bandera|flagge|bandeira|bandiera)\b")||
                    Regex.IsMatch(title,@"(?i)\b(?:map|emoji|icon|circle|button|coat of arms|proposed|mockup|roundel|orb|pin|variant proposal)\b"))return null;
            }else{
                if(!Regex.IsMatch(info,@"(?i)photograph|photos?\b|foto|фотограф|фото\b|negatives?\b|film negative|original glass")||
                    Regex.IsMatch(title,@"(?i)\b(?:illustration|painting|drawing|engraving|portrait|poster|cartoon|map|flag|logo|page|sketch|diagram)\b"))return null;
            }
            // Prefer a title matching the actual subject, and check its description too.
            string lower=title.ToLowerInvariant();
            string context=info.ToLowerInvariant();
            int score=words.Count(w=>lower.Contains(w))*3+words.Count(w=>context.Contains(w));
            if(flag){
                if(!exact&&!words.All(w=>lower.Contains(w)))return null;
                if(exact)score+=50;
            }else{
                int hits=words.Count(w=>context.Contains(w));
                if(words.Length>0&&(hits<Math.Min(2,words.Length)||!words.Any(w=>lower.Contains(w))))return null;
                if(words.Length>=3&&!context.Contains(words[words.Length-1])&&hits<3)return null;
                if(Regex.IsMatch(lower,@"\b(?:19[2-4]\d|1930s)\b"))score+=4;
                if(Regex.IsMatch(lower,@"\b(?:19[6-9]\d|20[0-2]\d)\b"))return null;
            }
            return new PortraitCandidate{Relevance=score,Title=title,Source=Page+id,Artist=Metadata(metadata,"Artist",180),License=license,Thumb=url};
        }
        internal static async Task<List<PortraitCandidate>> Media(string query,bool flag,CancellationToken cancel,HttpMessageHandler test=null,bool more=false){
            string term=MediaTerm(query,flag);
            var results=new List<PortraitCandidate>();
            string[] words=Regex.Split(term.ToLowerInvariant(),@"[^\p{L}0-9]+").Where(w=>w.Length>=3&&!Regex.IsMatch(w,@"^(?:the|and|photo|photograph|historical|photographs|archive|vintage|black|white|[12]\d{3}s?)$")).Distinct().ToArray();
            bool overloaded=false;
            for(int i=0;i<2;i++){
                cancel.ThrowIfCancellationRequested();
                var raw=await Get(MediaUrl(term,flag,i==1,overloaded),false,cancel,test).ConfigureAwait(false);
                var root=Plan.Json().DeserializeObject(Encoding.UTF8.GetString(raw)) as Map;
                if(root==null)throw Bad();
                var error=Value(root,"error") as Map;
                if(error!=null){
                    if(results.Count>0)break;
                    if(i==0){overloaded=(Value(error,"code") as string)=="cirrussearch-too-busy-error";continue;}
                    throw new InvalidDataException(Lang.T("Поиск Wikimedia Commons недоступен. Попробуйте позже или выберите файл.","Wikimedia Commons search is unavailable. Try again later or choose a file."));
                }
                var pages=Value(Value(root,"query") as Map,"pages") as object[];
                if(pages!=null)foreach(var page in pages.Take(16)){
                    var entry=MediaEntry(page as Map,flag,words,flag&&i==0);
                    if(entry==null||results.Any(c=>c.Source==entry.Source))continue;
                    if(flag&&i==1&&words.Length>0&&!words.Any(w=>entry.Title.ToLowerInvariant().Contains(w)))continue;
                    results.Add(entry);
                }
                if(results.Count>0&&(!more||!flag))break;
            }
            return results.OrderByDescending(c=>c.Relevance).ThenBy(c=>c.Title.Length).ToList();
        }
        internal static async Task<int> FillMedia(Plan p,IProgress<string> progress,CancellationToken ct,HttpMessageHandler test=null){
            int missed=0,number=0;
            var flags=new Dictionary<string,MediaArt>(StringComparer.OrdinalIgnoreCase);
            var used=new HashSet<string>();
            var targets=new List<Tuple<string,bool,bool,Action<MediaArt>>>();
            foreach(var item in p.Flags.Where(x=>!String.IsNullOrWhiteSpace(x.Query)&&x.Art==null)){
                var selected=item;targets.Add(Tuple.Create(item.Query,true,false,(Action<MediaArt>)(art=>selected.Art=art)));
            }
            foreach(var item in p.Events.Items.Where(x=>!String.IsNullOrWhiteSpace(x.PhotoQuery)&&x.Photo==null)){
                var selected=item;targets.Add(Tuple.Create(item.PhotoQuery,false,item.World,(Action<MediaArt>)(art=>selected.Photo=art)));
            }
            foreach(var t in targets){
                ct.ThrowIfCancellationRequested();number++;
                if(progress!=null)progress.Report(Lang.T("Подбор иллюстраций в Wikimedia Commons - ","Wikimedia Commons image search - ")+number+" / "+targets.Count);
                bool attached=false;
                try{
                    if(t.Item2&&flags.ContainsKey(t.Item1)){t.Item4(flags[t.Item1]);continue;}
                    var candidates=await Media(t.Item1,t.Item2,ct,test).ConfigureAwait(false);
                    foreach(var c in candidates.Where(a=>t.Item2||!used.Contains(a.Source)).Take(2)){
                        try{
                            var bytes=await Photo(c,ct,test).ConfigureAwait(false);
                            var art=MediaArt.FromBytes(bytes,t.Item2,t.Item3,c);
                            ct.ThrowIfCancellationRequested();
                            t.Item4(art);
                            if(t.Item2)flags[t.Item1]=art;
                            used.Add(c.Source);attached=true;break;
                        }catch(InvalidDataException){}
                    }
                }catch(OperationCanceledException){ct.ThrowIfCancellationRequested();}
                catch(HttpRequestException){return missed+targets.Count-number+1;}
                catch(InvalidDataException){}
                catch(ArgumentException){}
                catch(InvalidOperationException){}
                if(!attached)missed++;
            }
            return missed;
        }
    }
}
