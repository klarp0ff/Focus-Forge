using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Forge {
    internal static class InfluenceTests {
        static void Check(bool success,string what){
            if(!success)throw new Exception("Foreign influence failed: "+what);
        }
        static void Detect(string prompt,params string[] tags){
            var found=Influence.Detect(prompt,"USA");
            Check(found.SequenceEqual(tags),"detection: "+prompt+" -> "+string.Join(",",found));
        }
        static void Reject(string target,string ideology,int points){
            var plan=new Plan{Tag="USA"};
            var focus=new Focus{Influences=new List<Influence>{new Influence{Target=target,Ideology=ideology,Points=points}}};
            try{Influence.Script(plan,focus);}catch(InvalidDataException){return;}
            throw new Exception("Unexpected acceptance of invalid influence.");
        }
        static Plan Make(int count,int paths){
            var plan=new Plan{Tag="USA",Flexible=true,Paths=paths,Seed=2};
            for(int i=0;i<count;i++)plan.Nodes.Add(new Focus{Name="Группа "+i,Desc="Этап проекта."});
            return plan;
        }
        static void Hidden(Form form){
            form.ShowInTaskbar=false;form.Opacity=0;form.StartPosition=FormStartPosition.Manual;
            form.Location=new Point(-5000,-5000);form.Show();Application.DoEvents();
        }
        static Button Button(Form form,string text){
            return form.Controls.OfType<Button>().Single(b=>b.Text==text);
        }
        public static void Dialog(){
            var sample=Make(36,2);
            var original=new Influence{Target="FRA",Ideology="auto",Points=10};
            var draft=new List<Influence>{original};
            using(var form=new InfluenceDialog(sample,draft)){
                Hidden(form);
                var list=form.Controls.OfType<MetalPanel>().SelectMany(c=>c.Controls.OfType<ListBox>()).Single();
                list.SelectedIndex=0;
                Button(form,Lang.T("Убрать страну","Remove country")).PerformClick();
                Check(list.Items.Count==0 && draft.Count==1,"removal is staged");
                Button(form,Lang.T("Отмена","Cancel")).PerformClick();
                Check(draft.Count==1 && draft[0]==original,"cancel preserves list");
            }
            using(var form=new InfluenceDialog(sample,draft)){
                Hidden(form);
                var list=form.Controls.OfType<MetalPanel>().SelectMany(c=>c.Controls.OfType<ListBox>()).Single();
                list.SelectedIndex=0;
                var points=form.Controls.OfType<MetalPanel>().Where(c=>!(c is CountrySearch)).SelectMany(c=>c.Controls.OfType<TextBox>()).Single();
                points.Text="0";
                Button(form,Lang.T("Применить","Apply")).PerformClick();
                Check(form.DialogResult==DialogResult.None && draft[0].Points==10,"invalid popularity");
                points.Text="15";
                form.Controls.OfType<ComboBox>().Single().SelectedIndex=1;
                Button(form,Lang.T("Обновить","Update")).PerformClick();
                Check(list.Items.Count==1 && draft[0].Points==10,"editing is staged");
                var search=form.Controls.OfType<CountrySearch>().Single();
                search.Controls.OfType<TextBox>().Single().Text="ENG";
                Check(search.SelectedTag=="ENG","resolve country");
                Button(form,Lang.T("Применить","Apply")).PerformClick();
                Check(form.DialogResult==DialogResult.OK && draft.Count==2 && draft[0].Points==15 && draft[0].Ideology=="communism" &&
                    draft[1].Target=="ENG" && original.Points==10,"commit edits and pending new country");
            }
        }
        public static void Run(){
            Detect("США будут распространять социализм на Британию и Францию","ENG","FRA");
            Detect("В США придут к власти коммунисты, которые будут распространять социализм на Британию и Францию.","ENG","FRA");
            Detect("Повлиять на идеологию в Германии, СССР, США, ENG и Франции","GER","SOV","ENG","FRA");
            Detect("Поддержать коммунистов в Польше и Финляндии. Война с Германией.","POL","FIN");
            Detect("Экспорт революции в GER и FRA, затем война с Японией","GER","FRA");
            Detect("Spread socialism to Great Britain and to France. Fight Germany.","ENG","FRA");
            Detect("Распространить идеологию на Третий рейх, Францию, Францию и Британию","GER","FRA","ENG");
            Detect("Boost communist support among French and British unions.","FRA","ENG");
            Detect("Increase support for socialism in France and Germany.","FRA","GER");
            Detect("Не распространять социализм в ENG и FRA.");
            Detect("США переходят к коммунизму. Торговля с Британией и Францией.");
            Detect("Развить промышленность, увеличить число заводов. Экспорт станков в Германию.");
            Detect("Усилить влияние на климат и открыть торговлю в GER.");
            Detect("Поддержать коммунистов только в США.");
            Reject("USA","auto",10);Reject("ENG","keep",1);Reject("ENG","communism",0);
            Reject("AAA\n}","democratic",10);Reject("ENG","auto",51);Reject("GER","neutrality }",10);
            Reject(null,"communism",1);Reject("ENG",null,10);
            var p=Make(36,2);
            p.Nodes[13].Name="Лига Британии и Франции";
            p.Nodes[14].Name="Союз с соседями";
            p.Nodes[16].Desc="Поддержим британских и французских рабочих.";
            Check(Influence.Assign(p,new[]{"ENG","FRA","ENG","USA"},"auto",10)==2,"assignment count");
            var influence=p.Nodes[16];
            Check(influence.Influences.Count==2,"shared country-specific focus");
            Check(Influence.Assign(p,new[]{"ENG","FRA"},"communism",1)==0,"do not duplicate");
            Check(Influence.Availability(p,influence,1,11)=="available = { has_completed_focus = FF_USA_12 }","wait for political outcome");
            Check(Influence.Availability(p,influence,0,11)=="" && Influence.Availability(p,p.Nodes[12],1,11)=="","no gate on politics or root");
            Check(Influence.Describe(influence).Contains("ENG, FRA") && Influence.Describe(influence).Contains("+10"),"preview");
            var previous=Thread.CurrentThread.CurrentCulture;
            try{
                Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
                var text=Influence.Script(p,influence);
                foreach(string tag in new[]{"ENG","FRA"}){
                    Check(text.Contains("country_exists = "+tag),"country exists");
                    foreach(string group in new[]{"communism","democratic","neutrality","fascism"})
                        Check(text.Contains("has_government = "+group+" } "+tag+" = { add_popularity = { ideology = "+group+" popularity = 0.10 } }"),"runtime ideology and scope");
                }
            }finally{Thread.CurrentThread.CurrentCulture=previous;}
            var small=Make(5,2);
            Check(Influence.Assign(small,new[]{"GER"},"auto",1)==1 && small.Nodes[4].Influences.Count==1,"politics-only fallback");
            Check(Influence.Availability(small,small.Nodes[4],0,4)=="","no self-gate");
            var compact=Make(5,2);
            compact.Shape=1;
            var choices=Layout.Choices(compact.LayoutInfo());
            Check(Influence.Assign(compact,new[]{"FRA"},"auto",10)==1,"one country across all political routes");
            Check(choices.All(i=>compact.Nodes[i].Influences.Count==1)&&compact.Nodes.Sum(n=>n.Influences.Count)==2,"no shared finale");
            foreach(int count in new[]{11,24,36,64,100}){
                var tree=Make(count,2);tree.Shape=1;
                Influence.Assign(tree,new[]{"FRA"},"auto",10);
                var graph=tree.LayoutInfo();
                int index=tree.Nodes.FindIndex(f=>f.Influences.Count==1);
                Check(index>=0 && graph[index].Group==1 && graph[index].Excludes.Count==0,"shared diplomatic focus");
                string gate=Influence.Availability(tree,tree.Nodes[index],1,graph.FindLastIndex(a=>a.Group==0));
                Check(gate.Contains("OR = {") && Layout.Choices(graph).All(i=>gate.Contains("FF_USA_"+(i+1).ToString("D2"))),"any political choice in new trees");
            }
            var legacy=Demo.Soviet();
            Check(Influence.Assign(legacy,new[]{"FRA"},"communism",50)==1,"classic assignment");
            var final=legacy.Nodes[legacy.N()-1];
            string explicitEffect=Influence.Script(legacy,final);
            Check(!explicitEffect.Contains("has_government") && explicitEffect.Contains("FRA = { add_popularity = { ideology = communism popularity = 0.50 } }"),"explicit ideology");
            legacy.Check();
            var roundtrip=Plan.Json().Deserialize<Plan>(Plan.Json().Serialize(legacy));
            roundtrip.Check();
            Check(Influence.Script(roundtrip,roundtrip.Nodes[legacy.N()-1])==explicitEffect,"save and reload");
            final.Influences.Add(new Influence{Target="FRA",Ideology="auto",Points=1});
            bool rejected=false;
            try{legacy.Check();}catch(InvalidDataException){rejected=true;}
            Check(rejected,"duplicate country");
            Console.WriteLine("Foreign party popularity: OK");
        }
    }
}
