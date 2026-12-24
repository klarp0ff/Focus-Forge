using System;
using System.IO;
using System.Text;

namespace Forge {
    internal static class LocationTests {
        static void Check(bool success,string item){
            if(!success)throw new Exception("Location test failed: "+item);
        }
        static void Reject(Action test,string item){
            try{test();}
            catch(IOException){return;}
            throw new Exception("Unexpected location accepted: "+item);
        }
        static string Entry(string name,string path=null){
            return "version=\"0.4\"\r\ntags={\r\n    \"National Focuses\"\r\n}\r\n"+
                " name = \""+name+"\"  # test\r\nsupported_version=\"1.20.*\"\r\n"+
                (path==null?"":"path = \""+path+"\"\r\n");
        }
        static void Write(string file,string text){
            File.WriteAllText(file,text,new UTF8Encoding(true));
        }
        public static void Run(string spool){
            var parent=new DirectoryInfo(Path.GetFullPath(spool));
            Check(parent.Exists && parent.Parent!=null && parent.Parent.Name=="work","test location");
            for(var d=parent;d!=null;d=d.Parent)
                Check((d.Attributes & FileAttributes.ReparsePoint)==0,"test location is a link");
            string sandbox=Path.Combine(parent.FullName,"location-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Check(!Directory.Exists(sandbox) && !File.Exists(sandbox),"fresh sandbox");
            string data=Path.Combine(sandbox,@"Paradox Interactive\Hearts of Iron IV");
            string mods=Path.Combine(data,"mod");
            string external=Path.Combine(sandbox,@"Мои моды\Focus_Forge");
            string nested=Path.Combine(mods,"Focus_Forge");
            string outer=Path.Combine(mods,"Focus_Forge.mod");
            string inner=Path.Combine(external,"descriptor.mod");
            Directory.CreateDirectory(nested);
            Directory.CreateDirectory(external);
            string label;
            Action resolve=delegate{string ignored;Install.ResolveFolder(outer,out ignored);};
            Reject(resolve,"missing launcher descriptor");
            Write(outer,Entry(Install.Name,external));
            Reject(resolve,"missing inner descriptor");
            const string generator="Focus Forge - AI Focus Tree Generator";
            const string legacy="Focus Forge - Creator of Various Paths";
            foreach(var name in new[]{generator,legacy,"Focus Forge","Focus_Forge"}){
                Write(inner,Entry(name));
                foreach(string path in new[]{external,external.Replace('\\','/')+"/"}){
                    Write(outer,Entry(name,path));
                    Check(Install.ResolveFolder(outer,out label)==external&&label==name,"absolute "+name);
                }
                Write(Path.Combine(nested,"descriptor.mod"),Entry(name));
                Write(outer,Entry(name,"mod/Focus_Forge"));
                Check(Install.ResolveFolder(outer,out label)==nested&&label==name,"relative "+name);
            }
            Write(inner,Entry(generator));
            Write(outer,Entry(legacy,external));
            Reject(resolve,"different valid names in the two descriptors");
            Write(outer,Entry(generator,external));
            Write(inner,Entry(generator)+"remote_file_id=\"42\"\n");
            Reject(resolve,"published generator mod");
            string otherName=generator+" Extra";
            Write(outer,Entry(otherName,external));
            Write(inner,Entry(otherName));
            Reject(resolve,"generator name must match exactly");
            const string shortName="Focus Forge";
            string valid=Entry(shortName,external);
            Write(inner,Entry(shortName));
            Write(outer,valid);
            string other=Path.Combine(mods,"other.mod");
            Write(other,valid);
            Reject(delegate{string ignored;Install.ResolveFolder(other,out ignored);},"wrong launcher filename");
            foreach(string text in new[]{
                Entry("Unrelated",external),Entry("Focus_Forge",external),Entry(shortName),
                valid+"path=\"mod/Focus_Forge\"\n",valid+"name=\"Focus Forge\"\n",
                valid+"remote_file_id=\"123\"\n",valid+"archive=\"mod/test.zip\"\n",
                Entry(shortName)+"tags={\npath=\""+external+"\"\n}\n",
                Entry(shortName)+"# path=\""+external+"\"\n",valid+"version=\"1\" path=\"other\""
            }){
                Write(outer,text);Reject(resolve,"invalid launcher metadata");
            }
            foreach(string path in new[]{@"\\invalid\share\Focus_Forge",@"\\?\C:\Focus_Forge",
                @"..\Focus_Forge",@"mod\..\Focus_Forge",@"C:Focus_Forge",external+@":stream",
                Path.Combine(external,@"..\Focus_Forge"),external+@"\.",external+"."}){
                Write(outer,Entry(shortName,path));Reject(resolve,"invalid path");
            }
            foreach(string path in new[]{Path.Combine(sandbox,"Unrelated"),Path.Combine(sandbox,@"Steam\Focus_Forge"),
                Path.Combine(sandbox,@"steamapps\common\Focus_Forge"),Path.Combine(sandbox,@"workshop\content\394360\Focus_Forge"),
                Path.Combine(data,@"save games\Focus_Forge"),Path.Combine(sandbox,@"AnotherMod\Focus_Forge")}){
                Directory.CreateDirectory(path);
                Write(Path.Combine(path,"descriptor.mod"),Entry(shortName));
                if(path.Contains("AnotherMod"))Write(Path.Combine(Path.GetDirectoryName(path),"descriptor.mod"),Entry("Other mod"));
                Write(outer,Entry(shortName,path));Reject(resolve,"protected root "+path);
            }
            Write(outer,valid);
            foreach(string text in new[]{Entry("Unrelated"),Entry(Install.Name),Entry(shortName,external),
                Entry(shortName)+"REMOTE_FILE_ID = \"42\"\n","tags={\n name=\"Focus Forge\"\n}\n"}){
                Write(inner,text);Reject(resolve,"invalid inner descriptor");
            }
            Write(inner,Entry(shortName));
            Check(Install.ResolveFolder(outer,out label)==external,"restored valid pair");
            string sibling=Path.GetDirectoryName(external);
            Install.CheckProjectDestination(Path.Combine(sibling,"saved.json"),external,outer);
            Install.CheckProjectDestination(Path.Combine(sibling,@"Focus_Forge_backup\saved.json"),external,outer);
            foreach(string path in new[]{Path.Combine(external,"saved.json"),Path.Combine(external,@".focusforge\current.json"),
                Path.Combine(nested,"saved.json"),Path.Combine(data,@"save games\test.json"),Path.Combine(sibling,"wrong.txt")}){
                Reject(()=>Install.CheckProjectDestination(path,external,outer),"invalid export "+path);
            }
            Check(File.ReadAllText(outer)==valid&&File.ReadAllText(inner)==Entry(shortName),"no descriptor edits by resolver");
            Console.WriteLine("Local mod discovery, alias names, descriptor validation and isolated project destinations OK");
        }
    }
}
