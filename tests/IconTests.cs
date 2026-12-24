using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Forge {
    internal static class IconTests {
        static void Check(bool ok,string field){
            if(!ok)throw new Exception("Icon picker failed: "+field);
        }
        static void Topic(string title,string reward,string expected){
            var f=new Focus{Name=title,Desc="",Reward=reward};
            Check(IconPicker.Pick(f)==expected,title+" matched "+IconPicker.Pick(f));
        }
        static void LocalAssets(){
            string game=Countries.Game;
            if(String.IsNullOrEmpty(game))return;
            string source=Path.Combine(game,"interface","goals.gfx");
            if(!File.Exists(source))return;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(Match match in Regex.Matches(File.ReadAllText(source),
                "(?i)name\\s*=\\s*\"GFX_([A-Za-z0-9_]+)\"\\s*texturefile\\s*=\\s*\"gfx/interface/goals/\\1\\.dds\""))
                ids.Add(match.Groups[1].Value);
            foreach(string code in IconPicker.Catalog.Keys){
                Check(ids.Contains(code),"game sprite name "+code);
                string path=Path.Combine(game,"gfx","interface","goals",code+".dds");
                using(var stream=File.OpenRead(path)){
                    Check(stream.ReadByte()=='D' && stream.ReadByte()=='D' && stream.ReadByte()=='S' && stream.ReadByte()==' ',"DDS header "+code);
                }
            }
            Console.WriteLine("Local game sprite identifiers and DDS headers OK");
        }
        public static void Run(){
            Check(IconPicker.Catalog.Count>=100 && IconPicker.Valid(null) && IconPicker.Valid(""),"auto selection");
            foreach(var pair in IconPicker.Catalog)
                Check(Regex.IsMatch(pair.Key,@"\A(?:focus|goal)_[a-zA-Z0-9_]+\z") && !String.IsNullOrWhiteSpace(pair.Value),"catalog entry");
            foreach(var bad in new[]{" ","..","../goal_generic_army_tanks","GFX_goal_generic_army_tanks","goal_generic_army_tanks.dds","bad\nname","focus_unlisted"})
                Check(!IconPicker.Valid(bad),"invalid manual code");
            foreach(var key in ModWriter.Rewards.Keys.Concat(Extras.Rewards.Keys)){
                var f=new Focus{Name="Тема",Desc="",Reward=key};
                Check(IconPicker.Catalog.ContainsKey(IconPicker.Pick(f)),"default for "+key);
            }
            bool active=Lang.En;
            try{
                Lang.Test(true);
                Check(IconPicker.Catalog.Count>=100 && IconPicker.Catalog.Values.All(v=>!Regex.IsMatch(v,@"[А-Яа-яёЁ]")),"all labels in English");
                Check(IconPicker.Catalog["goal_generic_army_tanks"]=="Tanks","English tank icon");
                Lang.Test(false);
                Check(IconPicker.Catalog["goal_generic_army_tanks"]=="Танки","switch icon names back");
            }finally{Lang.Test(active);}
            Topic("Black flag of the communes","mandate","focus_spr_anarchism_knows_no_borders");
            Topic("Military coup","rally","focus_generic_military_dictatorship");
            Topic("Support for the unions","mandate","focus_generic_workers");
            Topic("Develop civilian factories","civilian","goal_generic_construct_civ_factory");
            Topic("Steel in the Urals","industry","focus_generic_steel");
            Topic("Heavy tanks","armor","focus_generic_heavy_tank");
            Topic("Mechanized infantry","army","focus_generic_mechanized");
            Topic("Naval aviation","aviation","goal_generic_air_naval_bomber");
            Topic("Flight school","pilots","focus_generic_pilot_training");
            Topic("Aircraft carriers","crews","goal_generic_navy_carrier");
            Topic("Convoy escorts","crews","focus_generic_escort_efficiency");
            Topic("Anti-submarine warfare","ships","goal_generic_navy_anti_submarine");
            Topic("Чёрное знамя коммун","mandate","focus_spr_anarchism_knows_no_borders");
            Topic("Танки на Урале","industry","goal_generic_army_tanks");
            Topic("Станки","army","focus_generic_modernize_industry");
            Topic("Новые выборы","rally","focus_generic_election");
            Topic("Подводный флот","navy","goal_generic_navy_submarine");
            Topic("Морская авиация","aviation","goal_generic_air_naval_bomber");
            Topic("Лётная школа","pilots","focus_generic_pilot_training");
            Topic("Авианосцы","crews","goal_generic_navy_carrier");
            Topic("Бомбардировщики","aircraft","goal_generic_air_bomber");
            Topic("Механизация пехоты","army","focus_generic_mechanized");
            Check(IconPicker.Pick(new Focus{Name="Новые горизонты",Desc="Организовать добычу нефти",Reward="mandate"})=="goal_generic_oil_refinery","description match");
            var graph=ExampleGraph.Soviet();
            IconPicker.Assign(graph);
            var sequence=graph.Nodes.Select(f=>f.Icon).ToArray();
            int distinct=sequence.Distinct().Count();
            Check(distinct>=28 && sequence.All(IconPicker.Catalog.ContainsKey),"diverse topic selection");
            var second=ExampleGraph.Soviet();
            IconPicker.Assign(second);
            Check(sequence.SequenceEqual(second.Nodes.Select(f=>f.Icon)),"deterministic choices");
            graph.Nodes[0].Name="Другое название";
            graph.Nodes[1].Icon="focus_generic_railroad";
            IconPicker.Assign(graph);
            Check(graph.Nodes[0].Icon==sequence[0] && graph.Nodes[1].Icon=="focus_generic_railroad","manual and saved selections preserved");
            var legacy=Demo.Soviet();
            IconPicker.Assign(legacy);
            Check(legacy.Nodes.All(f=>IconPicker.Catalog.ContainsKey(f.Icon)),"classic mode");
            var repeated=new Plan{Flexible=true,Paths=4,Seed=5};
            for(int i=0;i<61;i++)repeated.Nodes.Add(new Focus{Name="План "+i,Desc="Развитие",Reward="industry"});
            IconPicker.Assign(repeated);
            Check(repeated.Nodes.Select(f=>f.Icon).Distinct().Count()>=4,"repeated rewards");
            LocalAssets();
            Console.WriteLine("Icon selection: "+IconPicker.Catalog.Count+" codes, "+distinct+" distinct demo icons OK");
        }
    }
}
