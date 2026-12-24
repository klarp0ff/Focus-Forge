using System;
using System.IO;
using System.Linq;

namespace Forge {
    internal static class RestoreTests {
        static void Assert(bool value,string label){
            if(!value)throw new Exception("Restore test failed: "+label);
        }
        static void Reject(string root,string label){
            try{Install.RestoreAt(root);}
            catch(IOException){return;}
            throw new Exception("Restore unexpectedly accepted: "+label);
        }
        static void Matches(string[] files,byte[][] expected,string label){
            for(int i=0;i<files.Length;i++)
                Assert(File.Exists(files[i]) && File.ReadAllBytes(files[i]).SequenceEqual(expected[i]),label+" #"+i);
        }
        public static void Run(string spool){
            var parent=new DirectoryInfo(Path.GetFullPath(spool));
            Assert(parent.Exists && parent.Parent!=null && parent.Parent.Name=="work","isolated work spool");
            for(var d=parent;d!=null;d=d.Parent)
                Assert((d.Attributes & FileAttributes.ReparsePoint)==0,"spool must not traverse a link");
            string root=Path.Combine(parent.FullName,"restore-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Assert(!Directory.Exists(root) && !File.Exists(root),"new test folder");
            Directory.CreateDirectory(root);
            string desc=Path.Combine(root,"descriptor.mod");
            string text="version=\"1\"\nname=\""+Install.Name+"\"\n";
            File.WriteAllText(desc,text);
            var files=Install.Owned.Select(x=>Path.Combine(root,x)).ToArray();
            string history=Path.Combine(root,@".focusforge\history");
            Reject(root,"absent installation");
            Install.Commit(root,Demo.Soviet());
            var original=files.Select(File.ReadAllBytes).ToArray();
            string unrelated=Path.Combine(Path.GetDirectoryName(files[0]),"unrelated.txt");
            File.WriteAllText(unrelated,"keep");
            Directory.CreateDirectory(history);
            string before=Path.Combine(history,"older.json");
            File.WriteAllText(before,"keep");
            File.WriteAllText(desc,"name=\"unrelated\"");
            Reject(root,"wrong descriptor");
            Matches(files,original,"wrong descriptor kept files");
            File.WriteAllText(desc,text);
            for(int i=0;i<files.Length;i++){
                File.AppendAllText(files[i],"manual edit");
                var changed=files.Select(File.ReadAllBytes).ToArray();
                Reject(root,"edited file "+i);
                Matches(files,changed,"manual edit preserved");
                File.WriteAllBytes(files[i],original[i]);
            }
            File.Move(files[1],files[1]+".aside");
            Reject(root,"partial installation");
            Assert(!File.Exists(files[1]),"missing file not recreated");
            File.Move(files[1]+".aside",files[1]);
            Matches(files,original,"partial set preserved");
            Assert(!Directory.EnumerateDirectories(history).Any(),"no backup of invalid files");
            // Share.Read permits manifest verification but blocks renaming the final file on Windows.
            using(var held=File.Open(files[4],FileMode.Open,FileAccess.Read,FileShare.Read)){
                Reject(root,"locked manifest");
            }
            Matches(files,original,"all four previous moves rolled back");
            Assert(!Directory.EnumerateDirectories(history).Any(),"empty rollback directory removed");
            int expectedCount=files.Length+(File.Exists(Path.Combine(root,BookmarkFile.Relative))?1:0);
            string project=Install.RestoreAt(root);
            string archive=Path.GetDirectoryName(project);
            Assert(Path.IsPathRooted(project) && Path.GetFileName(project)=="project.json" &&
                Path.GetDirectoryName(archive)==history,"archive location");
            Assert(!files.Any(File.Exists) && Directory.GetFiles(archive).Length==expectedCount,"only installed files archived");
            var backup=files.Select((x,i)=>Path.Combine(archive,i==3?"project.json":Path.GetFileName(x)+".bak")).ToArray();
            Matches(backup,original,"archived bytes");
            Reject(root,"already restored");
            var plan=Plan.Load(project);
            Assert(plan.Tag=="SOV" && plan.Nodes.Count==24,"archived project reload");
            Install.Commit(root,plan);
            Matches(files,original,"fresh install after restore");
            Matches(backup,original,"prior archive preserved");
            Assert(Directory.GetDirectories(history).Length==1,"reinstall treated as fresh");
            Assert(File.ReadAllText(desc)==text && File.ReadAllText(unrelated)=="keep" &&
                File.ReadAllText(before)=="keep","unrelated files and descriptor untouched");
            Console.WriteLine("Restore / edit refusal / incomplete set / locked-file rollback / fresh reinstall OK");
        }
    }
}
