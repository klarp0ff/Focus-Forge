using System;
using System.Collections.Generic;

namespace Forge {
    // Indices always refer to the final, grouped list. There is no padding or rounding of the requested count.
    internal static class FlexibleLayout {
        static readonly string[][] Topics={
            new[]{"внутреннего кризиса","политической реформы","представительства регионов","разделения полномочий","борьбы за власть","местного самоуправления"},
            new[]{"региональной безопасности","двусторонних соглашений с соседями","создания союза с крупной державой","торговых миссий","международных гарантий","пограничных споров"},
            new[]{"транспортной инфраструктуры","гражданских фабрик","военных заводов","добычи и переработки сырья","промышленных исследований","энергетики"},
            new[]{"реформы генерального штаба","стрелкового оружия и артиллерии","бронетехники и механизации","подготовки личного состава","сухопутных доктрин","снабжения моторизованных частей"},
            new[]{"авиационной промышленности","истребительной авиации","бомбардировочной авиации","подготовки лётчиков","воздушной доктрины","обслуживания аэродромов"},
            new[]{"развития верфей","подводного флота","надводного флота","морской авиации","морской стратегии","подготовки экипажей"}
        };
        static readonly string[] LegacyNames={"политического курса","государственного управления","армии","промышленности","авиации","флота"};
        static readonly int[] Growth={3,2,1,5,4};
        static readonly string[] PoliticalSteps={
            "Проведи реформу в духе выбранного движения.",
            "Закрепи влияние движения в ключевых институтах.",
            "Подготовь общественный договор перед передачей власти."
        };

        public static List<Spot> Build(int total,int paths,int seed){
            if(total<5)throw new ArgumentOutOfRangeException("total");
            if(paths<0 || paths==1 || paths>total-2)throw new ArgumentOutOfRangeException("paths");
            if(seed<0 || seed>9999)throw new ArgumentOutOfRangeException("seed");
            if(2L*Math.Max(0,paths-3)+42>Int32.MaxValue)
                throw new ArgumentOutOfRangeException("paths",Lang.T("Координаты дерева выходят за пределы целых чисел.","Tree coordinates exceed integer range."));
            var result=new List<Spot>(total);
            if(paths==0)Legacy(result,total);
            else{
                // Reserve five independent starts whenever possible. Changing the number of paths
                // leaves every other block intact as long as all choices fit in the political budget.
                int normal=Math.Max(5,total/3+(total%3==2?1:0));
                int politics=total-paths<7?total:Math.Min(total-5,Math.Max(paths+2,normal));
                Politics(result,politics,paths,seed);
                int rest=total-politics;
                if(rest>=28)Extended(result,rest,seed);
                else if(rest>0)Compact(result,rest,seed);
                int shift=Math.Max(0,paths-3);
                if(shift!=0)foreach(var s in result)s.X+=s.Group==0?shift:2*shift;
            }
            if(result.Count!=total)throw new InvalidOperationException(Lang.T("Не совпало число фокусов в схеме.","The focus count does not match the layout."));
            return result;
        }

        static int Node(List<Spot> output,int group,int x,int y,string role,params int[] required){
            var s=new Spot{Group=group,X=2+7*group+x,Y=y,Role=role};
            s.All.AddRange(required);
            output.Add(s);
            return output.Count-1;
        }
        static int Merge(List<Spot> output,int group,int y,string role,bool any,int[] parents){
            int i=Node(output,group,0,y,role);
            (any?output[i].Any:output[i].All).AddRange(parents);
            return i;
        }
        static void Exclude(List<Spot> output,int[] choices){
            // These are explicit symmetric game links. Only the sibling list needs O(paths²) space.
            foreach(int i in choices){
                var links=output[i].Excludes;
                links.Capacity=choices.Length-1;
                foreach(int j in choices)if(i!=j)links.Add(j);
            }
        }
        static int Side(int group,int seed){
            return ((seed^(seed>>6)^(seed>>11))&(1<<group))==0 ? 1 : -1;
        }
        static string Development(int group,int theme,int step){
            return Lang.T("Этап ","Stage ")+step+Lang.T(". Покажи отдельный практический шаг в области ",". Describe a practical step in ")+Topics[group][theme%Topics[group].Length]+
                ". Назови местную проблему и конкретное решение.";
        }

        // The classic order differs from Separate.Names. All five departments unlock together.
        static void Legacy(List<Spot> output,int total){
            int political=total==5?5:total/6+(total%6==0?0:1);
            for(int g=0;g<(total==5?1:6);g++){
                int count=g==0?political:total/6+(g<total%6?1:0);
                for(int r=0;r<count;r++){
                    int parent=r>0?output.Count-1:political-1;
                    string role=Lang.T("Этап ","Stage ")+(r+1)+" из "+count+". Разработай конкретную меру для "+LegacyNames[g]+" в рамках заданного курса.";
                    if(g==0 && r==0)role="Покажи кризис страны и причины перемен.";
                    if(g==0 && r==count-1)role+=" Закрепи итоговый политический строй.";
                    if(g==0 && r==0)Node(output,0,0,0,role);
                    else Node(output,g,0,g==0?r:political+r,role,parent);
                }
            }
        }

        // All routes have equal length. Preparatory reforms precede the choice and its common finale.
        static void Politics(List<Spot> output,int count,int paths,int seed){
            int extra=count-paths-2,dir=Side(0,seed);
            int levels=Math.Min(PoliticalSteps.Length,extra/paths);
            Node(output,0,0,0,"Покажи кризис внутри страны и причину борьбы за власть.");
            Append(output,0,extra-levels*paths,seed);
            int head=output.Count-1,y=output[head].Y+1;
            var exits=new int[paths];
            for(int j=0;j<paths;j++)
                exits[j]=Node(output,0,dir*(2*j-paths+1),y,"Путь "+(j+1)+". "+
                    (j==0?"Представь главный курс из запроса.":"Предложи идейно отличный курс соперников.")+
                    " Назови политическую силу, пока без смены власти.",head);
            Exclude(output,exits);
            for(int layer=0;layer<levels;layer++){
                y++;
                for(int j=0;j<paths;j++)
                    exits[j]=Node(output,0,dir*(2*j-paths+1),y,"Путь "+(j+1)+". "+PoliticalSteps[layer],exits[j]);
            }
            Merge(output,0,y+1,"Общая передача власти победителям. Название и описание должны подходить любому политическому исходу.",true,exits);
        }

        static void Compact(List<Spot> output,int rest,int seed){
            var counts=new[]{0,1,1,1,1,1};
            for(int i=0;i<rest-5;i++)counts[Growth[i%5]]++;
            for(int g=1;g<6;g++){
                int size=counts[g],dir=Side(g,seed);
                string root=Development(g,0,1);
                if(size<5){
                    if(g==2)root+=" Учти доступность местных ресурсов.";
                    if(g==3)root+=" Увяжи реформу с подготовкой личного состава.";
                    if(g==4)root+=" Предусмотри подготовку новых лётчиков.";
                    if(g==5)root+=" Включи развитие морской авиации.";
                }
                int head=Node(output,g,0,0,root);
                if(size==1)continue;
                if(size==2){Node(output,g,0,1,Development(g,4,2),head);continue;}
                bool rival=(g==1 || g==5) && size>=4;
                int y=1;
                bool follow=size==5 && (g==1 || g==3);
                if(g==5 && size==5)head=Node(output,g,0,y++,Development(g,3,2),head);
                int width=size==5 && !rival && !follow?2:1;
                string intro=rival?"Выбери один из конкурирующих курсов. ":"";
                int left=Node(output,g,-dir*width,y,intro+Development(g,1,y+1),head);
                int right=Node(output,g,dir*width,y,intro+Development(g,2,y+1),head);
                if(size==3)continue;
                int[] ends={left,right};
                if(rival)Exclude(output,ends);
                else if(size==5 && !follow)ends=new[]{left,right,Node(output,g,0,y,Development(g,3,y+1),head)};
                else if(size==6){
                    y++;
                    ends[0]=Node(output,g,-dir,y,Development(g,3,y+1),left);
                    ends[1]=Node(output,g,dir,y,Development(g,5,y+1),right);
                }
                int join=Merge(output,g,y+1,(rival?"Подведи итог любого из двух курсов. ":"Объедини результаты параллельных проектов. ")+
                    Development(g,follow?3:4,y+2),rival,ends);
                if(follow)Node(output,g,0,y+2,Development(g,4,y+3),join);
            }
        }

        static void Shift(List<int> links,int delta){
            for(int i=0;i<links.Count;i++)links[i]+=delta;
        }
        static void Extended(List<Spot> output,int rest,int seed){
            // The five nonpolitical blocks of an original size-n graph occupy exactly 5n-2 positions.
            int n=Math.Min(10,(rest+2)/5);
            var source=Layout.Build(n,2,seed);
            int remainder=rest-(5*n-2);
            int[] add=new int[6];
            for(int i=0;i<5;i++)add[Growth[i]]=remainder/5+(i<remainder%5?1:0);
            int pos=source.FindIndex(s=>s.Group==1);
            for(int g=1;g<6;g++){
                int delta=output.Count-pos;
                while(pos<source.Count && source[pos].Group==g){
                    Spot s=source[pos++];
                    Shift(s.All,delta);Shift(s.Any,delta);Shift(s.Excludes,delta);
                    output.Add(s);
                }
                Append(output,g,add[g],seed);
            }
        }

        // Base trees end in one common result or two compatible, parallel results. Join those before
        // expanding. Every later stage has at most three parents and ends back on the group centre.
        static void Append(List<Spot> output,int g,int extra,int seed){
            if(extra==0)return;
            int head=output.Count-1,y=output[head].Y,dir=Side(g,seed);
            if(head>0 && output[head-1].Group==g && output[head-1].Y==y){
                head=Node(output,g,0,++y,"Согласуй две инициативы в общей программе развития.",head-1,head);
                extra--;
            }
            while(extra>0){
                if(extra<3){
                    y++;
                    head=Node(output,g,0,y,Development(g,(seed%6+y)%6,y+1),head);
                    extra--;
                    continue;
                }
                int width=extra==3 || extra==6 || (extra>=7 && ((seed+g+y)&1)==0)?2:3;
                var fronts=new int[width];
                y++;
                for(int i=0;i<width;i++)
                    fronts[i]=Node(output,g,dir*(2*i-width+1),y,Development(g,(seed%6+y+i)%6,y+1),head);
                bool any=(seed+g+y)%3==0;
                string join=any?"Развей результат любого из предложенных проектов.":"Объедини результаты параллельных проектов.";
                head=Merge(output,g,++y,join+(g==0?" Подготовь условия для дальнейшей борьбы за власть, пока без смены строя.":" Назови конкретный результат для страны."),any,fronts);
                extra-=width+1;
            }
        }
    }
}
