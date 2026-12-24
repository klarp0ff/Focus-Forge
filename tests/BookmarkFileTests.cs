using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge {
    internal static class BookmarkFileTests {
        static void Check(bool success,string what){
            if(!success)throw new Exception("1936 bookmark: "+what);
        }
        static void Reject(byte[] source,string tag,params string[] ids){
            byte[] edited;
            try{BookmarkFile.Rewrite(source,tag,ids,out edited);}
            catch(InvalidDataException){return;}
            throw new Exception("Unsafe bookmark data accepted.");
        }
        static string[] Ids(string tag){
            return new[]{"FF_"+tag+"_02","FF_"+tag+"_17","FF_"+tag+"_101"};
        }
        public static void Run(){
            var ids=Ids("GER");
            string original="\uFEFF# Тест { country }\r\nbookmarks = {\n"
                +" bookmark={date=1939.8.14.12 GER={focuses={untouched}}}\n"
                +" bookmark = { date=\"1936.1.1.12\"\r\n"
                +"  # GER={focuses={comment}}\n"
                +"  \"GER\"={version=dlc history=\"\\\"# GER = {\" ideas={oldA} available={GER={focuses={other}}}\n"
                +"    focuses={\"oldA\" # custom note }\r\n   oldB oldC} }\n"
                +"  GER={version=base focuses={one two}}\n"
                +"  GER={minor=yes}\n"
                +"  FRA={focuses={oldA oldB oldC}}\n"
                +"  effect={GER={focuses={ignore}}}\n"
                +" } }";
            string expected=original.Replace("\"oldA\" # custom",ids[0]+" # custom")
                .Replace("   oldB oldC","   "+ids[1]+" "+ids[2])
                .Replace("one two",string.Join(" ",ids))
                .Replace("{minor=yes}","{ focuses = { "+string.Join(" ",ids)+" } minor=yes}");
            var source=Encoding.UTF8.GetBytes(original);
            byte[] result,next;
            Check(BookmarkFile.Rewrite(source,"GER",ids,out result)==3,"DLC, base and missing list");
            Check(result.SequenceEqual(Encoding.UTF8.GetBytes(expected)),"preserving non-target content, comments and BOM");
            Check(BookmarkFile.Rewrite(result,"GER",ids,out next)==3&&next.SequenceEqual(result),"idempotence");
            Check(BookmarkFile.Rewrite(source,"USA",Ids("USA"),out next)==0&&next.SequenceEqual(source),"unknown country");
            Check(Encoding.UTF8.GetString(source)==original,"input bytes remain intact");
            var other=Encoding.ASCII.GetBytes("bookmarks={bookmark={date=1936.1.1 GER={focuses={}} GER={focuses={a b c d}}}}");
            Check(BookmarkFile.Rewrite(other,"GER",ids,out next)==2,"empty and long lists");
            Check(Encoding.ASCII.GetString(next).Split(new[]{string.Join(" ",ids)},StringSplitOptions.None).Length==3,"exactly three IDs");
            Reject(source,"GER",Ids("USA"));
            Reject(source,"GER",ids[0],ids[0],ids[2]);
            Reject(source,"GER",ids[0],ids[1],ids[2]+" } effect = { }");
            Reject(source,"GER}",ids);
            Reject(source,"GER",ids[0]);
            Reject(Encoding.ASCII.GetBytes("bookmarks = { bookmark = { date = 1936.1.1.12"),"GER",ids);
            Reject(Encoding.ASCII.GetBytes("bookmarks={bookmark={date=1936.1.1 GER={focuses={a={}}}}}"),"GER",ids);
            if(!String.IsNullOrEmpty(Countries.Game)){
                string path=Path.Combine(Countries.Game,BookmarkFile.Relative);
                if(File.Exists(path)){
                    byte[] file=File.ReadAllBytes(path);
                    foreach(var tag in new[]{"GER","SOV","FRA","USA"}){
                        ids=Ids(tag);
                        int count=BookmarkFile.Rewrite(file,tag,ids,out result);
                        int expectedCount=Regex.Matches(Encoding.ASCII.GetString(file),"(?m)^[ \\t]*\"?"+tag+"\"?\\s*=\\s*\\{").Count;
                        Check(count==expectedCount&&count>0,"installed variants for "+tag);
                        foreach(var id in ids)Check(Regex.Matches(Encoding.ASCII.GetString(result),id+@"\b").Count==count,"installed ID "+id);
                        Console.WriteLine("1936 "+tag+" - "+count+" country entries checked in memory");
                    }
                }
            }
            Console.WriteLine("1936 bookmark parsing, DLC variants, exact byte preservation and input checks OK");
        }
    }
}
