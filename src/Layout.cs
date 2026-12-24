using System;
using System.Collections.Generic;

namespace Forge {
    internal sealed class Spot {
        public int Group, X, Y;
        public string Role;
        public List<int> All = new List<int>();
        public List<int> Any = new List<int>();
        public List<int> Excludes = new List<int>();
    }

    // The ordering is also the on-disk order. IDs in edges are absolute, zero-based indices.
    internal static class Layout {
        public static List<int> Choices(List<Spot> list) {
            var result = new List<int>();
            for(int i=0;i<list.Count;i++)
                if(list[i].Group==0 && list[i].Excludes.Count!=0)result.Add(i);
            return result;
        }

        public static List<Spot> Build(int n,int paths,int seed) {
            if(n<6 || n>10)throw new ArgumentOutOfRangeException("n");
            if(paths!=2 && paths!=3)throw new ArgumentOutOfRangeException("paths");
            if(seed<0 || seed>9999)throw new ArgumentOutOfRangeException("seed");
            var graph=new List<Spot>(n*6);
            new Branch(graph,0,seed).Politics(n+2,paths);
            new Branch(graph,1,seed).Foreign(n-1);
            new Branch(graph,2,seed).Industry(n);
            new Branch(graph,3,seed).Army(n+1);
            new Branch(graph,4,seed).Air(n-1);
            new Branch(graph,5,seed).Navy(n-1);
            if(graph.Count!=6*n)throw new InvalidOperationException(Lang.T("Неверное число фокусов в схеме.","Incorrect number of focuses in the layout."));
            return graph;
        }

        sealed class Branch {
            readonly List<Spot> graph;
            readonly int group,center,dir;
            readonly bool variant;
            public Branch(List<Spot> list,int part,int seed) {
                graph=list; group=part;
                center=2+7*part;
                // Stable across .NET versions. No path count or previous branch state in the seed.
                int bits=(seed ^ (seed>>6) ^ (seed>>11));
                dir=(bits & (1<<part))==0 ? 1 : -1;
                variant=((seed + seed/(part+2) + seed/64) & 1)!=0;
            }
            int Add(int x,int y,string role,params int[] parents) {
                var s=new Spot {Group=group, X=center+dir*x, Y=y, Role=role};
                s.All.AddRange(parents);
                graph.Add(s);
                return graph.Count-1;
            }
            int Either(int x,int y,string role,params int[] parents) {
                int id=Add(x,y,role);
                graph[id].Any.AddRange(parents);
                return id;
            }
            void Exclusive(params int[] ids) {
                foreach(int i in ids)foreach(int j in ids)if(i!=j)graph[i].Excludes.Add(j);
            }
            public void Politics(int count,int paths) {
                int surplus=count-2*paths-2;
                bool extraLegs=surplus==2 || surplus>=5;
                if(extraLegs)surplus-=2;
                int head=Add(0,0,"Покажи конкретный внутренний кризис страны и причину борьбы за власть.");
                int y=1;
                if(surplus==1)head=Add(0,y++,"Покажи провал экстренной реформы и раскол правящей элиты.",head);
                if(surplus>=3){
                    int l=Add(-2,y,"Выведи на политическую сцену местные движения и их требования.",head);
                    int r=Add(2,y,"Покажи раскол государственных институтов и борьбу за контроль над ними.",head);
                    var delegates=new List<int>{l,r};
                    if(surplus==4)delegates.Add(Add(0,y,"Вовлеки профессиональные союзы в подготовку реформ.",head));
                    head=Add(0,++y,"Собери представителей противоборствующих сил для выбора нового курса.",delegates.ToArray());
                    y++;
                }
                int gap=paths==3?2:1;
                int[] choices=new int[paths],ends=new int[paths];
                for(int p=0;p<paths;p++){
                    int x=p*2-gap;
                    choices[p]=Add(x,y,"Путь "+(p+1)+". "+(p==0?"Заяви главный курс из запроса.":"Предложи конкурирующий политический курс.")+
                        " Назови его сторонников. Пока без смены власти.",head);
                }
                Exclusive(choices);
                y++;
                for(int p=0;p<paths;p++)
                    ends[p]=Add(p*2-gap,y,"Путь "+(p+1)+". Проведи характерную для этого курса реформу и преодолей сопротивление соперников.",choices[p]);
                if(extraLegs){
                    y++;
                    for(int p=0;p<paths;p+=paths-1)
                        ends[p]=Add(p*2-gap,y,"Путь "+(p+1)+". Закрепи контроль сторонников над ключевым институтом страны.",ends[p]);
                }
                Either(0,y+1,"Общий финал. Оформи передачу власти победителям без привязки текста к конкретному пути или идеологии.",ends);
            }
            public void Foreign(int count) {
                int baseId=Add(0,0,"Определи внешнеполитическую угрозу и положение страны в регионе.");
                int a=Add(-1,1,"Выбери самостоятельный курс через двусторонние соглашения с конкретными соседями.",baseId);
                int b=Add(1,1,"Выбери конкурирующий курс на союз с подходящей крупной державой или блоком.",baseId);
                Exclusive(a,b);
                int y=2;
                if(count==9 || (count==6 && variant)){
                    a=Add(-1,y,"Закрепи самостоятельный курс региональным договором о ненападении.",a);
                    b=Add(1,y++,"Согласуй конкретные гарантии безопасности с выбранным союзником.",b);
                }
                int h=Either(0,y++,"Общий итог выбранной стратегии. Учреди постоянное дипломатическое представительство.",a,b);
                if(count==6 && variant)return;
                if(count==5){Add(0,y,"Проведи конференцию о спорном вопросе на границе или торговом пути.",h);return;}
                int w=count==8?2:1;
                int l=Add(-w,y,"Договорись о доступе к региональным рынкам и торговым путям.",h);
                int r=Add(w,y,"Организуй военные миссии за рубежом и обмен опытом.",h);
                if(count==6)return;
                var agreements=new List<int>{l,r};
                if(count==8)agreements.Add(Add(0,y,"Проведи посредническую миссию в конкретном региональном конфликте.",h));
                Add(0,y+1,"Собери результаты дипломатических миссий в общую программу безопасности.",agreements.ToArray());
            }
            public void Industry(int count) {
                int root=Add(0,0,"Начни с инфраструктуры конкретного промышленного района и транспортных узлов.");
                int l=Add(-2,1,"Разверни сеть гражданских фабрик и назови местное производство.",root);
                int r=Add(2,1,"Организуй производство вооружений на конкретном военном заводе.",root);
                int lab=count==10?Add(0,1,"Создай инженерное бюро для общего промышленного плана.",root):-1;
                l=Add(-2,2,"Обеспечь промышленность подходящим местным сырьём или его переработкой.",l);
                r=Add(2,2,"Освой серийную сборку и стандартизацию комплектующих для военных заказов.",r);
                int middle=-1;
                if(lab>=0)middle=Add(0,2,"Разработай отечественные станки для обеих отраслей.",lab);
                else if(count==7 || count==9){
                    int a=graph[l].All[0], b=graph[r].All[0];
                    string role="Свяжи новые центры производства общей энергосетью.";
                    middle=variant?Either(0,2,role,a,b):Add(0,2,role,a,b);
                }
                int y=3;
                if(count>=8){
                    l=Add(-2,y,"Механизируй добычу и доставку сырья к предприятиям.",l);
                    r=Add(2,y++,"Размести резервные мастерские вдали от границы.",r);
                }
                var requirements=new List<int>{l,r};
                if(middle>=0)requirements.Add(middle);
                Add(0,y,"Объедини гражданские и военные разработки в институт промышленных исследований.",requirements.ToArray());
            }
            public void Army(int count) {
                int root=Add(0,0,"Перестрой работу генерального штаба с учётом географии страны.");
                int l=Add(-2,1,"Перевооружи пехоту и унифицируй стрелковое оружие.",root);
                int c=Add(0,1,"Подготовь командные кадры и систему обучения резервистов.",root);
                int r=Add(2,1,"Создай бронетанковые части под особенности местности.",root);
                bool middle=count==8 || count>=10;
                int w=middle?2:1;
                int guns=variant?Either(-w,2,"Разверни полковую артиллерию для огневой поддержки.",l,c):
                    Add(-w,2,"Согласуй действия пехоты и подготовленных артиллерийских расчётов.",l,c);
                int motor=Add(w,2,"Механизируй пехоту для взаимодействия с бронетехникой.",c,r);
                int staff=middle?Add(0,2,"Научи офицеров пользоваться полевой связью и штабными картами.",c):-1;
                int y=3;
                if(count>=9){
                    guns=Add(-w,y,"Создай мобильные батареи и артиллерийскую разведку.",guns);
                    motor=Add(w,y,"Организуй ремонтные и топливные колонны для подвижных соединений.",motor);
                    if(count==11)staff=Add(0,y,"Проведи штабные игры на одном из вероятных направлений войны.",staff);
                    y++;
                }
                var exercises=new List<int>{guns,motor};
                if(staff>=0)exercises.Add(staff);
                Add(0,y,"Закрепи общевойсковую доктрину в уставе по итогам манёвров.",exercises.ToArray());
            }
            public void Air(int count) {
                int root=Add(0,0,"Организуй авиационную промышленность и сборку самолётов в подходящем городе.");
                int y=1;
                if(count==6 || count==9)root=Add(0,y++,"Подготовь сеть аэродромов и ремонтных мастерских.",root);
                int l=Add(-2,y,"Сделай ставку на истребители и перехват над промышленными районами.",root);
                int c=Add(0,y,"Открой школу пилотов и разработай программу лётной подготовки.",root);
                int r=Add(2,y++,"Сформируй бомбардировочные эскадрильи для конкретной задачи.",root);
                string doctrine="Разработай воздушную доктрину с учётом состава авиации страны.";
                int h=variant?Either(0,y++,doctrine,l,c,r):Add(0,y++,doctrine,l,c,r);
                if(count>=7){
                    l=Add(-1,y,"Организуй службу наблюдения, оповещения и наведения истребителей.",h);
                    r=Add(1,y++,"Отработай взаимодействие ударной авиации с наземными войсками.",h);
                    if(count>=8)Add(0,y,"Сведи воздушные и наземные службы в единое оперативное командование.",l,r);
                }
            }
            public void Navy(int count) {
                int root=Add(0,0,"Разработай программу верфей и ремонта кораблей с учётом доступа к морю.");
                int y=1;
                if(count>=7){
                    int l=Add(-1,y,"Подготовь экипажи и офицеров флота.",root);
                    int r=Add(1,y++,"Организуй морскую авиацию и наблюдение за побережьем.",root);
                    root=Add(0,y++,"Наладь обмен данными между моряками и лётчиками.",l,r);
                }else if(count==5)root=Add(0,y++,"Организуй береговые базы морской авиации.",root);
                int a=Add(-1,y,"Выбери стратегию подводной войны против морских коммуникаций.",root);
                int b=Add(1,y++,"Выбери альтернативную стратегию надводных сил и охраны конвоев.",root);
                Exclusive(a,b);
                if(count==6 || count==9){
                    a=Add(-1,y,"Привлеки морскую авиацию к поиску целей для подлодок.",a);
                    b=Add(1,y++,"Обеспечь воздушное прикрытие надводной эскадры.",b);
                }
                int result=Either(0,y++,"Утверди морскую доктрину для выбранного состава флота, не требуя обе стратегии.",a,b);
                if(count==8)Add(0,y,"Проведи итоговые учения на важном для страны морском маршруте.",result);
            }
        }
    }
}
