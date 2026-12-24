using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge {
    internal static class BookmarkFile {
        internal const string Relative=@"common\bookmarks\the_gathering_storm.txt";

        sealed class Token {
            public int Start,End,Close=-1;
            public string Text;
            public char Kind;
        }
        static InvalidDataException Bad(){
            return new InvalidDataException(Lang.T("Не удалось разобрать файл выбора страны 1936 года. Отключите замену значков или проверьте файлы игры.",
                "Could not read the 1936 country selection file. Disable custom preview icons or verify the game files."));
        }
        // Offsets always refer to the original bytes. Skip comments, and keep quoted
        // country tags distinct from control characters in descriptions and DLC names.
        static List<Token> Scan(string s){
            var tokens=new List<Token>();
            var stack=new Stack<int>();
            int i=s.StartsWith("\u00ef\u00bb\u00bf",StringComparison.Ordinal)?3:0;
            while(i<s.Length){
                char ch=s[i];
                if(ch<=' '){i++;continue;}
                if(ch=='#'){
                    while(i<s.Length&&s[i]!='\n'&&s[i]!='\r')i++;
                    continue;
                }
                var token=new Token{Start=i};
                if(ch=='"'){
                    i++;
                    while(i<s.Length&&s[i]!='"'){
                        if(s[i]=='\\')i++;
                        i++;
                    }
                    if(i>=s.Length)throw Bad();
                    token.Text=s.Substring(token.Start+1,i-token.Start-1);
                    i++;
                }else if(ch=='{'||ch=='}'||ch=='='){
                    token.Kind=ch;
                    if(ch=='{')stack.Push(tokens.Count);
                    if(ch=='}'){
                        if(stack.Count==0)throw Bad();
                        tokens[stack.Pop()].Close=tokens.Count;
                    }
                    i++;
                }else{
                    while(i<s.Length&&s[i]>' '&&"{}=#\"".IndexOf(s[i])<0)i++;
                    token.Text=s.Substring(token.Start,i-token.Start);
                }
                token.End=i;
                tokens.Add(token);
            }
            if(stack.Count!=0)throw Bad();
            return tokens;
        }
        static IEnumerable<int> Values(List<Token> t,int parent,string key){
            int end=parent<0?t.Count:t[parent].Close;
            for(int i=parent+1;i<end;i++){
                if(t[i].Kind=='{'){i=t[i].Close;continue;}
                if(t[i].Text!=key||i+1>=end||t[i+1].Kind!='=')continue;
                if(i+2>=end)throw Bad();
                yield return i+2;
            }
        }
        static IEnumerable<int> Blocks(List<Token> t,int parent,string key){
            foreach(int i in Values(t,parent,key)){
                if(t[i].Kind!='{')throw Bad();
                yield return i;
            }
        }
        static void SetFocuses(List<Token> t,int country,string[] ids,StringBuilder output){
            var lists=Blocks(t,country,"focuses").ToList();
            if(lists.Count==0){
                output.Insert(t[country].End," focuses = { "+string.Join(" ",ids)+" } ");
                return;
            }
            // Replace the list's identifiers from right to left so all neighbouring
            // whitespace and comments, including ones inside the list, survive.
            foreach(int block in lists.AsEnumerable().Reverse()){
                int n=t[block].Close-block-1;
                if(n==0)output.Insert(t[block].End," "+string.Join(" ",ids)+" ");
                for(int j=n-1;j>=0;j--){
                    Token old=t[block+j+1];
                    if(old.Kind!='\0')throw Bad();
                    string replacement=j>=ids.Length?"":ids[j];
                    if(j==n-1&&n<ids.Length)replacement=string.Join(" ",ids.Skip(j));
                    output.Remove(old.Start,old.End-old.Start).Insert(old.Start,replacement);
                }
            }
        }
        internal static int Rewrite(byte[] source,string tag,string[] ids,out byte[] edited){
            if(source==null||!Regex.IsMatch(tag??"",@"\A[A-Z]{3}\z")||ids==null||ids.Length!=3||
               ids.Any(id=>!Regex.IsMatch(id??"",@"\AFF_"+tag+@"_(?:0[1-9]|[1-9][0-9]{1,9})\z"))||
               ids.Distinct(StringComparer.Ordinal).Count()!=3)
                throw new InvalidDataException(Lang.T("Укажите три разных фокуса выбранной страны.","Select three different focuses belonging to this country."));
            // A reversible one-byte character mapping avoids changing encoding,
            // line endings, BOM or any other part of the installed bookmark.
            var codec=Encoding.GetEncoding(28591);
            string s=codec.GetString(source);
            var t=Scan(s);
            var targets=new List<int>();
            foreach(int root in Blocks(t,-1,"bookmarks"))
            foreach(int bookmark in Blocks(t,root,"bookmark")){
                var dates=Values(t,bookmark,"date").ToArray();
                if(dates.Length!=1||!Regex.IsMatch(t[dates[0]].Text??"",@"\A1936(?:\.[0-9]+){2,3}\z"))continue;
                targets.AddRange(Blocks(t,bookmark,tag));
            }
            edited=source;
            if(targets.Count==0)return 0;
            var output=new StringBuilder(s);
            targets.Reverse();
            foreach(int country in targets)SetFocuses(t,country,ids,output);
            edited=codec.GetBytes(output.ToString());
            return targets.Count;
        }
    }
}
