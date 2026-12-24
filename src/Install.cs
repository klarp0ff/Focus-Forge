using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;

namespace Forge {
    internal static class Install {
        internal static readonly string[] Owned={
            @"common\national_focus\ff_generated.txt",
            @"localisation\russian\ff_generated_l_russian.yml",
            @"localisation\english\ff_generated_l_english.yml",
            @".focusforge\current.json",
            @".focusforge\installed.sha256"
        };
        internal const string Name="Focus Forge - AI Focus Tree Generator";
        const string Basename="Focus_Forge";
        const string DescriptorName=Basename+".mod";
        static readonly string[] SupportedNames={
            Name, "Focus Forge", Basename, "Focus Forge - Creator of Various Paths"
        };
        const StringComparison IC=StringComparison.OrdinalIgnoreCase;

        public static string Descriptor { get {
            string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,Environment.SpecialFolderOption.DoNotVerify);
            return String.IsNullOrEmpty(docs)?String.Empty:Path.Combine(docs,@"Paradox Interactive\Hearts of Iron IV\mod",DescriptorName);
        } }
        // Display hint only. Loading or changing files requires both local descriptors.
        public static string Folder { get {
            string label;
            string root=TryResolve(out label);
            if(root!=null)return root;
            return String.IsNullOrEmpty(Descriptor)?Basename:Path.Combine(Path.GetDirectoryName(Descriptor),Basename);
        } }
        public static string Active { get {
            string label;
            string root=TryResolve(out label);
            return root==null?null:Path.Combine(root,Owned[3]);
        } }
        public static string DisplayName { get {
            string label;
            return TryResolve(out label)==null?Name:label;
        } }
        static string TryResolve(out string label){
            try{return ResolveFolder(Descriptor,out label);}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            catch(System.Security.SecurityException){}
            catch(ArgumentException){}
            catch(NotSupportedException){}
            label=null;return null;
        }
        static bool Within(string file,string directory){
            if(String.IsNullOrEmpty(directory))return false;
            string dir=Path.GetFullPath(directory).TrimEnd('\\','/');
            return file.Equals(dir,IC)||file.StartsWith(dir+@"\",IC);
        }
        static string LocalPath(string raw){
            string path=(raw??"").Replace('/','\\').TrimEnd('\\');
            if(!Regex.IsMatch(path,@"\A[A-Za-z]:\\") || path.Substring(2).Contains(":") ||
               path.IndexOfAny(Path.GetInvalidPathChars())>=0)
                throw new IOException(Lang.T("Укажите полный путь на локальном диске.","Enter an absolute path on a local drive."));
            foreach(string part in path.Substring(3).Split('\\')){
                if(part.Length==0 || part.EndsWith(".",StringComparison.Ordinal) || part.EndsWith(" ",StringComparison.Ordinal) ||
                   part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                    throw new IOException(Lang.T("Недопустимый компонент пути.","Invalid path component."));
            }
            var drive=new DriveInfo(path.Substring(0,3));
            if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)
                throw new IOException(Lang.T("Нужен локальный диск. Сетевые папки не поддерживаются.","Select a local drive. Network folders are unsupported."));
            return Path.GetFullPath(path);
        }
        static void ExcludeProtected(string path){
            const string reserved=@"^(?:steam(?:apps|library)?|workshop|steamworkshop|windows|program files(?: \(x86\))?|programdata|(?:steaml|steama|worksh|progra)~\d+)$";
            if(path.Split('\\').Any(part=>Regex.IsMatch(part,reserved,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)) || Within(path,Countries.Game))
                throw new IOException(Lang.T("Выберите отдельную папку вне Steam, Workshop, игры и системных каталогов.","Choose a separate folder outside Steam, the Workshop, the game and system folders."));
        }
        static string ReadDescriptor(string file){
            VerifyPath(file);
            if(!File.Exists(file))throw new IOException(Lang.T("Не найден ","File missing - ")+file+Lang.T(". Создайте локальный мод Focus Forge в лаунчере Paradox с папкой Focus_Forge.",". Create a local Focus Forge mod in the launcher with a folder called Focus_Forge."));
            using(var fd=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(fd.Length<1 || fd.Length>65536)throw new IOException(Lang.T("Недопустимый размер файла ","Invalid file size for ")+file+".");
                string text;
                try{using(var r=new StreamReader(fd,new UTF8Encoding(false,true),false))text=r.ReadToEnd().TrimStart('\uFEFF');}
                catch(DecoderFallbackException e){throw new IOException(Lang.T("Сохраните дескриптор в UTF-8.","Save the descriptor as UTF-8."),e);}
                if(text.IndexOf('\0')>=0 || Regex.IsMatch(text,@"(?i)\b(?:remote_file_id|archive)\s*="))
                    throw new IOException(Lang.T("Нужен отдельный локальный мод без идентификатора Workshop и без архива.","Choose a local mod without a Workshop ID or archive."));
                return text;
            }
        }
        // Allow quoted, top-level fields, never directives nested in tags or
        // repeated assignments. Quoted labels may contain spaces and Cyrillic.
        static string Value(string text,string field){
            string result=null;
            int depth=0;
            foreach(string raw in text.Split('\n')){
                string line=raw.Trim();
                if(line.Length==0||line[0]=='#')continue;
                var match=Regex.Match(line,@"(?i)^"+field+@"\s*=\s*""([^""]+)""\s*(?:#.*)?$");
                if(match.Success){
                    if(depth!=0 || result!=null)throw new IOException(Lang.T("Повторное или вложенное поле ","Duplicate or nested field ")+field+Lang.T(" в дескрипторе."," in the descriptor."));
                    result=match.Groups[1].Value;
                    continue;
                }
                string tokens=Regex.Replace(line,@"""[^""]*""|#.*","");
                if(tokens.IndexOf('"')>=0 || Regex.IsMatch(tokens,@"(?i)\b"+field+@"\s*="))
                    throw new IOException(Lang.T("Проверьте поле ","Check field ")+field+Lang.T(" в дескрипторе."," in the descriptor."));
                foreach(char ch in tokens){
                    if(ch=='{')depth++;
                    else if(ch=='}')depth--;
                    if(depth<0)throw new IOException(Lang.T("Лишняя скобка в дескрипторе.","Extra closing brace in the descriptor."));
                }
            }
            if(depth!=0)throw new IOException(Lang.T("Проверьте скобки в дескрипторе.","Check the braces in the descriptor."));
            return result;
        }
        static string ModName(string text){
            string name=Value(text,"name");
            if(!SupportedNames.Contains(name,StringComparer.Ordinal))
                throw new IOException(Lang.T("Допустимые имена мода - ","Supported mod names - ")+string.Join(", ",SupportedNames)+".");
            return name;
        }
        internal static string ResolveFolder(string launcher,out string label){
            launcher=LocalPath(launcher);
            string modDir=Path.GetDirectoryName(launcher);
            if(!Path.GetFileName(launcher).Equals(DescriptorName,IC) || !Path.GetFileName(modDir).Equals("mod",IC))
                throw new IOException(Lang.T("Используйте файл mod\\","Use the mod\\")+DescriptorName+Lang.T(" из лаунчера Paradox."," file created by the Paradox launcher."));
            ExcludeProtected(launcher);
            string outer=ReadDescriptor(launcher);
            label=ModName(outer);
            string declared=Value(outer,"path");
            if(String.IsNullOrEmpty(declared))throw new IOException(Lang.T("В Focus_Forge.mod отсутствует путь к папке мода.","Focus_Forge.mod does not contain a mod folder path."));
            declared=declared.Replace('/','\\').TrimEnd('\\');
            if(declared.Equals(@"mod\Focus_Forge",IC))declared=Path.Combine(modDir,Basename);
            string root=LocalPath(declared);
            if(!Path.GetFileName(root).Equals(Basename,IC) || Within(launcher,root) ||
               (!String.IsNullOrEmpty(Countries.Game) && Within(Path.GetFullPath(Countries.Game),root)))
                throw new IOException(Lang.T("Укажите отдельную папку с именем Focus_Forge.","Choose a separate folder called Focus_Forge."));
            string data=Path.GetDirectoryName(modDir);
            if(Within(root,data) && !root.Equals(Path.Combine(modDir,Basename),IC))
                throw new IOException(Lang.T("В каталоге данных HOI4 можно использовать только mod\\Focus_Forge.","Inside the HOI4 data directory, only mod\\Focus_Forge is supported."));
            ExcludeProtected(root);
            VerifyPath(root);
            for(string part=root;part!=null;part=Path.GetDirectoryName(part)){
                if(File.Exists(Path.Combine(part,"hoi4.exe")) || File.Exists(Path.Combine(part,"steam.exe")) ||
                   (part!=root && File.Exists(Path.Combine(part,"descriptor.mod"))))
                    throw new IOException(Lang.T("Папка мода находится внутри игры, Steam или другого мода.","The mod folder is inside Steam, the game, or another mod."));
            }
            if(CheckRoot(root)!=label)throw new IOException(Lang.T("Имена в Focus_Forge.mod и descriptor.mod должны совпадать.","Names in Focus_Forge.mod and descriptor.mod must match."));
            return root;
        }
        internal static void CheckProjectDestination(string dest,string folder,string descriptor){
            string gameData=String.IsNullOrEmpty(descriptor)?null:Path.GetDirectoryName(Path.GetDirectoryName(descriptor));
            if(!dest.EndsWith(".json",IC)||Within(dest,folder)||Within(dest,gameData))
                throw new IOException(Lang.T("Выберите файл .json за пределами папок игры и мода. Для мода есть отдельная кнопка установки.","Choose a .json file outside the game and mod folders. Use Install to update the mod."));
            ExcludeProtected(dest);
            VerifyPath(dest);
            for(string dir=Path.GetDirectoryName(dest);dir!=null;dir=Path.GetDirectoryName(dir))
                if(File.Exists(Path.Combine(dir,"descriptor.mod")) || File.Exists(Path.Combine(dir,"hoi4.exe")))
                    throw new IOException(Lang.T("Сохраните проект за пределами папок игры и модов.","Save the project outside the game and mod folders."));
        }
        public static void SaveProject(string file,Plan plan){
            plan.Check();Wars.Ready(plan);
            string dest=LocalPath(Path.GetFullPath(file));
            CheckProjectDestination(dest,Folder,Descriptor);
            if(File.Exists(dest)){
                try{Plan.Load(dest);}
                catch(Exception){throw new IOException(Lang.T("Этот файл не похож на проект Focus Forge. Выберите новое имя.","This file does not look like a Focus Forge project. Choose another filename."));}
            }
            Put(dest,Encoding.UTF8.GetBytes(Plan.Json().Serialize(plan)));
        }

        static string Hash(byte[] buf) {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(buf)).Replace("-","");
        }
        static void VerifyPath(string path){
            var parents=new Stack<string>();
            for(string part=Path.GetFullPath(path);part!=null;part=Path.GetDirectoryName(part))parents.Push(part);
            foreach(string part in parents){
                try{ if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)throw new IOException(Lang.T("Нельзя изменять мод через ссылку или соединение папок.","Cannot change the mod through a symlink or junction.")); }
                catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            }
        }
        // Keep v0.4 hashes for the original five/eight files. Optional files
        // are listed after the hashes, in canonical order, with narrow paths.
        static bool ExtraFile(string rel){
            return rel==BookmarkFile.Relative||StoryEvents.SafePath(rel)||PathFlags.SafePath(rel)||rel==MapColors.Relative||Regex.IsMatch(rel,@"\Agfx\\leaders\\FocusForge\\ff_leader_(?:[2-9]|[1-9][0-9]{1,8})\.dds\z") ||
                (Regex.IsMatch(rel,@"\Acommon\\decisions\\(?:categories\\)?[A-Za-z0-9_ -]+\.txt\z")&&Decisions.SafePath(rel));
        }
        static readonly string[] BaseFiles=Owned.Concat(new[]{Leader.CharacterFile}).Concat(Leader.ArtFiles).ToArray();
        static string Relative(string root,string path){return path.Substring(root.TrimEnd('\\').Length+1);}
        static string Manifest(byte[][] data,string[] paths){
            string root=Path.GetDirectoryName(Path.GetDirectoryName(paths[4]));
            string hashes=string.Join("\n",data.Where((a,i)=>i!=4&&a!=null).Select(Hash));
            return hashes+string.Concat(paths.Where((f,i)=>data[i]!=null).Select(f=>Relative(root,f)).Where(ExtraFile).Select(r=>"\n+"+r));
        }
        static string[] Paths(string root){
            var files=Owned.Select(x=>Path.Combine(root,x)).ToList();
            var actor=Path.Combine(root,Leader.CharacterFile);
            var art=Leader.ArtFiles.Select(x=>Path.Combine(root,x)).ToArray();
            if(File.Exists(actor)||art.Any(File.Exists))files.Add(actor);
            if(art.Any(File.Exists))files.AddRange(art);
            if(File.Exists(files[4])){
                if(new FileInfo(files[4]).Length>16777216)throw new IOException(Lang.T("Слишком большой список файлов мода.","The mod file list is too large."));
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var line in File.ReadLines(files[4],Encoding.UTF8)){
                    if(!line.StartsWith("+",StringComparison.Ordinal))continue;
                    string r=line.Substring(1);
                    if(!ExtraFile(r)||!seen.Add(r))throw new IOException(Lang.T("Проверьте список дополнительных файлов мода.","Check the list of additional mod files."));
                    var path=Path.Combine(root,r);
                    VerifyPath(path);files.Add(path);
                }
            }
            return files.ToArray();
        }
        static string CheckRoot(string root){
            string text=ReadDescriptor(Path.Combine(root,"descriptor.mod"));
            string name=ModName(text);
            if(Value(text,"path")!=null)throw new IOException(Lang.T("Путь к папке можно указывать только во внешнем Focus_Forge.mod.","Only the external Focus_Forge.mod can specify the mod path."));
            foreach(var path in Owned.Concat(new[]{Leader.CharacterFile}).Concat(Leader.ArtFiles))VerifyPath(Path.Combine(root,path));
            VerifyPath(Path.Combine(root,@".focusforge\history"));
            return name;
        }
        public static void Run(Plan p){
            WithGameClosed(root=>{ Commit(root,p); return null; });
        }
        public static string Restore(){
            return WithGameClosed(RestoreAt);
        }
        static string WithGameClosed(Func<string,string> action){
            using(var mutex=new Mutex(false,@"Local\FocusForgeInstall01")){
                bool owns=false;
                try{
                    try{owns=mutex.WaitOne(0);}catch(AbandonedMutexException){owns=true;}
                    if(!owns)throw new IOException(Lang.T("Другая копия программы уже меняет файлы мода.","Another copy of Focus Forge is updating the mod."));
                    var games=Process.GetProcessesByName("hoi4");
                    foreach(var game in games)game.Dispose();
                    if(games.Length!=0)throw new IOException(Lang.T("Завершите игру перед изменением мода.","Close HOI4 before updating the mod."));
                    string label;
                    string root=ResolveFolder(Descriptor,out label);
                    return action(root);
                } finally{ if(owns)mutex.ReleaseMutex(); }
            }
        }
        static byte[][] ReadVerified(string[] files){
            if(files.Where((x,i)=>i!=1&&i!=2||File.Exists(x)).Any(x=>!File.Exists(x)||new FileInfo(x).Length>int.MaxValue)||!File.Exists(files[1])&&!File.Exists(files[2]))
                throw new IOException(Lang.T("Неполный или чужой комплект файлов. Программа не будет его менять.","The mod files are incomplete or belong to another project. No changes were made."));
            var old=files.Select(x=>File.Exists(x)?File.ReadAllBytes(x):null).ToArray();
            if(old[1]==null||old[2]==null){
                // Only 0.4.3 projects explicitly selecting a single language may omit a localization.
                try{
                    var data=Plan.Json().Deserialize<Plan>(Encoding.UTF8.GetString(old[3]));
                    if(data==null||data.Language!=(old[1]==null?"english":"russian"))throw new InvalidDataException();
                }catch(Exception){throw new IOException(Lang.T("Отсутствует локализация установленного проекта.","The installed project's localisation is missing."));}
            }
            if(!old[4].SequenceEqual(Encoding.UTF8.GetBytes(Manifest(old,files))))
                throw new IOException(Lang.T("Установленные файлы менялись вручную. Чтобы сохранить правки, операция остановлена.","Installed files were manually edited. Stopped to protect your changes."));
            return old;
        }
        static string ArchiveName(string[] files,int index){
            return index==3?"project.json":(files[index].IndexOf(@"\decisions\",IC)>=0||files[index].IndexOf(@"\flags\",IC)>=0?index+"-":"")+Path.GetFileName(files[index])+".bak";
        }
        static string RunId(){
            return DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
        }
        internal static string RestoreAt(string root){
            root=Path.GetFullPath(root);
            CheckRoot(root);
            var files=Paths(root);
            if(!files.Any(File.Exists))throw new IOException(Lang.T("Здесь нет установленного дерева Focus Forge.","No Focus Forge tree installed."));
            var old=ReadVerified(files);
            var archive=Path.Combine(root,@".focusforge\history",RunId());
            var dest=Enumerable.Range(0,files.Length).Select(i=>Path.Combine(archive,ArchiveName(files,i))).ToArray();
            VerifyPath(archive);
            if(Directory.Exists(archive)||File.Exists(archive))throw new IOException(Lang.T("Папка архива уже существует. Повторите операцию.","Archive folder already exists. Try again."));
            Directory.CreateDirectory(archive);
            var moved=new List<int>(files.Length);
            try{
                // Archive the focus tree first, then its localisation and project. Roll back in reverse.
                for(int i=0;i<files.Length;i++){
                    if(old[i]==null)continue;
                    VerifyPath(files[i]); VerifyPath(dest[i]);
                    if(!old[i].SequenceEqual(File.ReadAllBytes(files[i])))
                        throw new IOException(Lang.T("Файлы мода изменились во время архивации.","Mod files changed while being archived."));
                    File.Move(files[i],dest[i]);
                    moved.Add(i);
                    if(!old[i].SequenceEqual(File.ReadAllBytes(dest[i])))
                        throw new IOException(Lang.T("Не удалось сверить файл в архиве.","Could not verify an archived file."));
                }
                return dest[3];
            }catch(Exception error){
                bool incomplete=false;
                moved.Reverse();
                foreach(int i in moved){
                    try{
                        VerifyPath(files[i]); VerifyPath(dest[i]);
                        // Never overwrite a file recreated by another program during rollback.
                        File.Move(dest[i],files[i]);
                    }catch(Exception){ incomplete=true; }
                }
                if(incomplete)
                    throw new IOException(Lang.T("Не все файлы удалось вернуть на место. Не запускайте игру. Оставшиеся файлы находятся в папке ","Could not restore every file. Do not start the game. The remaining files are in ")+archive+".",error);
                try{VerifyPath(archive);Directory.Delete(archive,false);}
                catch(IOException){}catch(UnauthorizedAccessException){}
                throw;
            }
        }
        static void Put(string file,byte[] buf){
            string parent=Path.GetDirectoryName(file);
            VerifyPath(file); Directory.CreateDirectory(parent);
            string tmp=Path.Combine(parent,".ff-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var s=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){s.Write(buf,0,buf.Length);s.Flush(true);}
                if(File.Exists(file))File.Replace(tmp,file,null); else File.Move(tmp,file);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal static void Commit(string root,Plan p){
            p.Check(); CheckRoot(root);
            var before=Paths(root);
            bool fresh=!before.Any(File.Exists);
            var existing=fresh?new byte[before.Length][]:ReadVerified(before);
            var added=new List<string>();
            var run=RunId();
            var stage=Path.Combine(root,@".focusforge\build-"+run);
            VerifyPath(stage);Directory.CreateDirectory(stage);
            try{
                ModWriter.Write(stage,p);
                var src=new[]{@"common\national_focus\ff_"+p.Tag+".txt",@"localisation\russian\ff_"+p.Tag+"_l_russian.yml",@"localisation\english\ff_"+p.Tag+"_l_english.yml"};
                var desired=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var path in Directory.GetFiles(stage,"*",SearchOption.AllDirectories)){
                    string rel=Relative(stage,path);
                    if(BaseFiles.Skip(5).Contains(rel)||ExtraFile(rel)){desired.Add(rel);added.Add(rel);}
                    else if(!src.Contains(rel)&&rel!="descriptor.mod")throw new IOException(Lang.T("Файл вне списка установки.","File is outside the installation list."));
                }
                var ordered=BaseFiles.Where(x=>Owned.Contains(x)||desired.Contains(x))
                    .Concat(added.Where(ExtraFile).OrderBy(r=>r,StringComparer.Ordinal)).Select(x=>Path.Combine(root,x));
                var files=ordered.Concat(before).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var old=new byte[files.Length][];
                var body=new byte[files.Length][];
                for(int i=0;i<files.Length;i++){
                    VerifyPath(files[i]);
                    int prior=Array.IndexOf(before,files[i]);
                    if(prior>=0)old[i]=existing[prior];
                    else if(File.Exists(files[i])||Directory.Exists(files[i]))
                        throw new IOException(Lang.T("Уже есть посторонний файл ","A file exists at ")+Path.GetFileName(files[i])+Lang.T(". Установка отменена.",". Installation stopped."));
                    if(i>=5 && desired.Contains(Relative(root,files[i])))body[i]=File.ReadAllBytes(Path.Combine(stage,Relative(root,files[i])));
                }
                for(int i=0;i<3;i++){if(i==1&&p.Language=="english"||i==2&&p.Language=="russian")continue;body[i]=File.ReadAllBytes(Path.Combine(stage,src[i]));if(body[i].Length<100)throw new IOException(Lang.T("Пустой файл дерева.","Empty focus file."));}
                var script=Encoding.UTF8.GetString(body[0]);
                if(Regex.Matches(script,@"(?m)^\s*focus\s*=\s*\{").Count!=p.Nodes.Count || script.Count(x=>x=='{')!=script.Count(x=>x=='}'))throw new IOException(Lang.T("Проверка файла фокусов не пройдена.","Focus file validation failed."));
                body[3]=Encoding.UTF8.GetBytes(Plan.Json().Serialize(p));body[4]=Encoding.UTF8.GetBytes(Manifest(body,files));
                if(!fresh){
                    var prev=Path.Combine(root,@".focusforge\history",run);
                    VerifyPath(prev);Directory.CreateDirectory(prev);
                    for(int i=0;i<before.Length;i++)if(existing[i]!=null)Put(Path.Combine(prev,ArchiveName(before,i)),existing[i]);
                }
                var done=new List<int>();
                try{
                    foreach(int i in Enumerable.Range(5,files.Length-5).Concat(new[]{1,2,0,3,4})){
                        VerifyPath(files[i]);
                        if(old[i]==null?File.Exists(files[i]):!old[i].SequenceEqual(File.ReadAllBytes(files[i])))throw new IOException(Lang.T("Файлы модифицировались во время установки.","Mod files changed during installation."));
                        if(body[i]==null&&old[i]==null)continue;
                        if(body[i]==null)File.Delete(files[i]);else Put(files[i],body[i]);
                        done.Add(i);
                        if(body[i]!=null&&!body[i].SequenceEqual(File.ReadAllBytes(files[i])))throw new IOException(Lang.T("Не удалось сверить файлы после записи.","File verification after installation failed."));
                    }
                }catch(Exception){
                    done.Reverse();
                    foreach(var i in done){
                        if(body[i]==null?File.Exists(files[i]):!File.Exists(files[i]) || !body[i].SequenceEqual(File.ReadAllBytes(files[i])))continue;
                        if(old[i]==null)File.Delete(files[i]);else Put(files[i],old[i]);
                    }
                    throw;
                }
            }finally{
                // Remove only this build's known files and empty staging folders.
                try{
                    foreach(string x in new[]{@"common\national_focus\ff_"+p.Tag+".txt",@"localisation\russian\ff_"+p.Tag+"_l_russian.yml",@"localisation\english\ff_"+p.Tag+"_l_english.yml","descriptor.mod"}){
                        var f=Path.Combine(stage,x); VerifyPath(f); if(File.Exists(f))File.Delete(f);
                    }
                    foreach(string x in added.Concat(Leader.ArtFiles).Concat(new[]{Leader.CharacterFile,BookmarkFile.Relative})){var f=Path.Combine(stage,x);VerifyPath(f);if(File.Exists(f))File.Delete(f);}
                    foreach(var x in new[]{@"common\bookmarks",@"gfx\flags\medium",@"gfx\flags\small",@"gfx\flags",@"gfx\event_pictures\FocusForge",@"gfx\event_pictures","events",@"common\countries",@"common\decisions\categories",@"common\decisions",@"common\national_focus",@"common\characters",@"localisation\russian",@"localisation\english","common","localisation",@"gfx\leaders\FocusForge",@"gfx\leaders","gfx","interface",""}){
                        var d=Path.Combine(stage,x);VerifyPath(d); if(Directory.Exists(d)&&!Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d,false);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
