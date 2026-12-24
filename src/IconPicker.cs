using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Forge {
    // Whitelist only IDs whose GFX_ name and actual DDS basename match in the vanilla game.
    // No model field, path or directory listing can add new entries at run time.
    internal static class IconPicker {
        static readonly Dictionary<string,string> RussianNames=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string,string> EnglishNames=new Dictionary<string,string>(StringComparer.Ordinal);
        public static Dictionary<string,string> Catalog{get{return Lang.En?EnglishNames:RussianNames;}}
        sealed class Entry {
            public string Code;
            public int Group;
            public string[] Stems;
            public HashSet<string> Rewards;
        }
        static readonly List<Entry> Entries=new List<Entry>();
        static readonly Regex Breaks=new Regex(@"[^\p{L}\p{Nd}]+",RegexOptions.CultureInvariant);
        static void Add(string id,string label,string english,int group,string rewards,string stems){
            var keys=stems.Split('|');
            for(int i=0;i<keys.Length;i++)keys[i]=" "+keys[i];
            RussianNames.Add(id,label);
            EnglishNames.Add(id,english);
            Entries.Add(new Entry{Code=id,Group=group,Stems=keys,
                Rewards=new HashSet<string>(rewards.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal)});
        }
        static void G(string code,string label,string english,int group,string rewards,string stems){Add("goal_generic_"+code,label,english,group,rewards,stems);}
        static void F(string code,string label,string english,int group,string rewards,string stems){Add("focus_generic_"+code,label,english,group,rewards,stems);}
        static IconPicker(){
            G("dangerous_deal","Политический кризис","Political crisis",0,"crisis","кризис|раскол|обострен|ультимат|crisis|political crisis|split|ultimatum|rupture");
            G("forceful_treaty","Принуждение","Coercion",0,"strike","принужд|давлени|жестк|навяза|coercion|pressure|impose|enforce");
            F("workers","Рабочее движение","Labor movement",0,"strike","стачк|забастов|рабочи|профсоюз|strike|union|worker|labour|labor|picket|trade union");
            F("workers_and_farmers_rise","Народное восстание","Popular uprising",0,"strike crisis","восстан|революц|мятеж|ревком|revolt|revolution|uprising|insurgent|rebellion|insurrection|mutiny|civil war");
            Add("focus_spr_anarchism_knows_no_borders","Анархизм","Anarchism",0,"","анарх|черное знамя|черный флаг|anarch|black flag|black banner");
            F("self_management","Самоуправление","Self-government",0,"reform","самоуправ|самоорганиз|коммун |коммуны|коммунам|вольных совет|self management|self government|commune|grassroots");
            F("communist","Коммунизм","Communism",0,"","коммуниз|коммунист|большев|марксиз|communist|communism|marxist|bolshevik");
            F("social_democracy","Социал-демократия","Social democracy",0,"","социал демокр|социалис|демократ|democracy|social democra|socialist|democratic");
            F("monarchy_1","Монархия","Monarchy",0,"","царск|царя|монарх|реставрац|императ|корол|monarch|royal|king|queen|emperor|tsar|restoration|crown");
            F("military_dictatorship","Военная диктатура","Military dictatorship",0,"","хунт|диктатур|военный переворот|dictator|junta|military coup|military rule");
            F("spread_fascism","Фашизм","Fascism",0,"","фашис|фашизм|нацист|fascis|nazi|blackshirt");
            F("soviet_politics","Советская политика","Soviet politics",0,"","политбюро|совнарком|президиум|вкп|politburo|presidium|sovnarkom|soviet politics|soviet union");
            F("election","Выборы","Elections",0,"reform","выборы|выборов|баллотир|избирател|election|electoral|campaign trail");
            F("vote","Голосование","Voting",0,"reform","голосован|бюллетен|референдум|кандидат|vote|ballot|referendum|voting|candidate");
            F("universal_suffrage","Избирательное право","Suffrage",0,"","право голос|избирательное право|избирательны|suffrage|voting rights|right to vote");
            F("court","Судебная реформа","Judicial reform",0,"","судебн|правосуд|трибунал|конституц|закон|court|judicial|justice|tribunal|constitution|law ");
            F("improve_the_administration","Государственное управление","Public administration",0,"mandate","администрац|правительств|аппарат|министерств|реформ|administration|ministry|government|bureaucracy|reform");
            F("freedom_council","Совет представителей","Council of representatives",0,"rally","съезд|делегат|представител|совет |советов|парламент|council|representative|delegate|assembly|parliament");
            F("public_meetings","Собрания","Public meetings",0,"rally","собрани|митинг|сход|комитет|обсужден|meeting|rally|committee|gathering");
            F("printing_press","Печать","Printing press",0,"","типограф|печатн|пресс|газет|листовк|press|printing|newspaper|leaflet|publisher");
            G("propaganda","Агитация","Propaganda",0,"rally","агитац|пропаганд|плакат|propaganda|agitation|poster|pamphlet");
            G("political_pressure","Политическая власть","Political power",0,"mandate","власт|мандат|политическ|лидер|power|political|mandate|authority|leader");
            G("national_unity","Национальное единство","National unity",0,"unity","единств|сплочен|единени|консолидац|unity|unification|solidarity|cohesion");
            G("neutrality_focus","Нейтралитет","Neutrality",0,"reform","нейтрал|невмешатель|neutral|non intervention|non aligned");
            F("conspiracy","Заговор","Conspiracy",0,"crisis","заговор|расправ|подполь|чистк|переворот|conspir|plot|underground|purge|coup");
            F("agricultural_subsidies","Земледелие","Agriculture",2,"","продовольств|хлеб|урожай|зерн|аграрн|сельск|крестьян|agricultur|food|bread|harvest|grain|peasant|farm");
            F("education","Образование","Education",0,"","просвещен|образовани|грамотност|учител|университет|school|teacher|literacy|university|education");
            F("welfare","Социальная политика","Social policy",0,"unity","социальн|пенси|медицин|больниц|жиль|welfare|pension|health|hospital|housing");
            F("radio_communication","Радиосвязь","Radio communications",2,"electronics","радио|телеграф|связи|связь|сигнал|radio|telegraph|communications|signal");

            G("alliance","Альянс","Alliance",1,"alliance","альянс|коалици|лига|alliance|coalition|league|faction");
            G("major_alliance","Военный союз","Military alliance",1,"alliance","союзник|военный союз|блок|антант|стратегический союз|military alliance|entente|allies|bloc ");
            G("improve_relations","Улучшение отношений","Improve relations",1,"diplomacy","отношен|переговор|дипломат|дружб|сближени|diploma|relations|negotiat|friendship|rapprochement");
            F("diplomatic_treaty","Дипломатический договор","Diplomatic treaty",1,"diplomacy","договор|соглашен|пакт|ненападен|подписан|treaty|pact|non aggression|agreement|accord");
            F("conference","Международная конференция","International conference",1,"diplomacy","конференц|конгресс|переговорн|саммит|conference|summit|congress|convention");
            F("world_peace","Мирное урегулирование","Peace settlement",1,"","мирный|мирного|примирен|посредничеств|урегулирован|peace|reconciliation|settlement|mediation|armistice");
            G("trade","Международная торговля","International trade",1,"","торгов|товарообмен|экспорт|импорт|рынк|trade|commerce|market|export|import");
            G("military_deal","Военная помощь","Military aid",1,"","военная помощь|военной помощи|поставк|военные мисси|помощь союз|military aid|equipment shipments|military mission");
            G("intelligence_exchange","Обмен разведданными","Intelligence exchange",1,"","разведданн|разведк|шпион|агентур|спецслужб|intelligence|espionage|spy|spies|secret service");
            G("demand_territory","Территориальные претензии","Territorial claims",1,"","территориальн|границ|претензи|аннекси|border|territor|claim|annex|frontier");
            F("baltic_sea_fleet","Балтийское море","Baltic Sea",5,"","балтик|балтийск|кронштадт|baltic|kronstadt|baltic sea");
            F("black_sea_focus","Чёрное море","Black Sea",5,"","черномор|черное море|черного моря|севастопол|black sea|sevastopol");

            G("construct_infrastructure","Инфраструктура","Infrastructure",2,"infrastructure","инфраструктур|мосты|туннел|infrastructure|bridge|tunnel");
            F("railroad","Железные дороги","Railways",2,"infrastructure","поезд|железн|рельс|эшелон|магистрал|rail|train |trains|locomotive|railway|railroad");
            F("improve_roads","Автодороги","Roads",2,"infrastructure","дорог|шоссе|трасс|автострад|road|highway|motorway");
            G("construct_civ_factory","Гражданская фабрика","Civilian factory",2,"civilian","фабрик|гражданск|текстиль|civilian|textile|civilian factor|civilian industry");
            G("construct_civilian","Гражданское строительство","Civilian construction",2,"civilian","стройк|строитель|мастерск|строим|civilian construction|workshop|housing project");
            G("construct_mil_factory","Военный завод","Military factory",2,"military","военный завод|военных завод|военная промышлен|оружейн|арсенал|military factor|armament|arsenal|munitions|arms plant");
            F("military_industry","Оборонная промышленность","Defense industry",2,"military","военный заказ|оборонн|военные заказ|военное производств|defense industry|defence industry|military industry|war production");
            G("construct_military","Военное строительство","Military construction",2,"military","военное строи|мобилизация промышлен|перевооружение завод|military construction|industrial mobilization|retool");
            G("construction","Стройплощадки","Construction sites",2,"infrastructure","сооружен|новостро|строительн|construction|building site");
            G("construction2","Снабжение","Supply",2,"logistics","снабжени|снабдить|логист|logistics|resupply|provisions|logistic");
            F("supply_line","Пути подвоза","Supply lines",3,"logistics","пути подвоза|тылов|склад|транспорт|доставк|supply|depot|transport|warehouse|supply line");
            G("production","Производство","Production",2,"industry","производств|предприят|промышлен|завод|production|industry|industrial|enterprise|factory|factories|manufactur");
            G("production2","Металлургия","Metallurgy",2,"steel","металлург|прокат|доменн|плавк|мартен|metallurg|furnace|smelt|rolling mill");
            F("steel","Сталь","Steel",2,"steel","сталь|стали |сталелитей|стальн|сплав|steel|steelwork|alloy");
            F("coal_mining","Уголь","Coal mining",2,"","уголь|угля|каменноугол|шахт|coal|collier|coalfield");
            F("resource_extraction","Добыча ресурсов","Resource extraction",2,"","недр|ресурс|сырь|добыч|рудник|месторожден|resource|mining|mine |mines|ore |mineral|extraction");
            G("oil_refinery","Нефтепереработка","Oil refining",2,"","нефт|добыча нефт|добычи нефт|добычу нефт|бензин|топлив|горюч|oil|refiner|petroleum|fuel|gasoline|oilfield");
            F("electrification","Электрификация","Electrification",2,"","электрифик|электростанц|энерг|электросет|гэс|electri|power grid|power station|power plant");
            F("mass_production","Серийный выпуск","Mass production",2,"industry","серийн|конвейер|стандартиз|сборк|детал|mass production|assembly line|standardiz|standardis");
            F("modernize_industry","Модернизация","Modernization",2,"industry","модернизац|станк|оборудован|технологи|moderniz|modernis|machine tool|machinery|equipment");
            G("scientific_exchange","Научный обмен","Scientific exchange",2,"electronics","научн|эксперт|инженер|электроник|science|scientific|engineer|electronics");
            Add("focus_research","Исследования","Research",2,"industry electronics","исследован|институт|лаборатор|ученые|research|laborator|institute|scientist");
            F("nuclear_development","Атомная программа","Nuclear program",2,"","атомн|ядерн|уран|nuclear|atomic|uranium");
            Add("focus_rocketry","Ракетная техника","Rocketry",2,"","ракет|rocket|missile|rocketry");

            G("army_doctrines","Сухопутная доктрина","Army doctrine",3,"army","устав|доктрин|учени|маневр|army|land doctrine|army doctrine|maneuver|manoeuvre|exercise");
            F("army_doctrines_2","Генеральный штаб","General staff",3,"army","штаб|оперативн|стратеги|командовани|general staff|high command|headquarters|strategic plan");
            F("military_academy","Военная академия","Military academy",3,"army mobilize","офицер|командир|курсы|академи|училищ|officer|commander|academy|cadet");
            F("manpower","Пополнение армии","Army recruitment",3,"volunteers","добровол|пополнен|новобран|призыв|volunteer|recruit|conscription|draftee|enlist|manpower");
            F("limited_social_mobilization","Мобилизация","Mobilization",3,"mobilize","мобилизац|запас|резерв|mobiliz|mobilis|reservist|reserves");
            G("allies_build_infantry","Пехота","Infantry",3,"volunteers","пехот|стрелков|батальон|гарнизон|infantry|rifleman|battalion|garrison");
            G("special_forces","Спецназ","Special forces",3,"mobilize","спецназ|специальн|горнострелк|диверсант|special forces|commando|mountaineer|special operations");
            G("small_arms","Стрелковое оружие","Small arms",3,"infantry","винтовк|пистолет|пулемет|стрелковое оруж|автомат|rifle|machine gun|small arms|pistol|submachine");
            G("army_artillery","Артиллерия","Artillery",3,"artillery","батаре|артиллер|пушк|миномет|гаубиц|artillery|mortar|howitzer|batteries|battery");
            G("army_artillery2","Тяжёлые орудия","Heavy guns",3,"artillery","оруди|ствол|калибр|дальнобойн|heavy gun|siege gun|heavy artillery|long range gun");
            G("army_tanks","Танки","Tanks",3,"armor","танк|бронетех|бронев|танков|tank|armor|armour|panzer");
            G("build_tank","Выпуск танков","Tank production",3,"armor","танкостро|гусениц|танковый завод|шасси|tank factor|tank production|tank assembly|chassis");
            F("heavy_tank","Тяжёлые танки","Heavy tanks",3,"armor","тяжелый танк|тяжелых танк|тяжелые танк|heavy tank|heavy armor|heavy armour");
            G("army_motorized","Моторизация","Motorization",3,"mechanization","моториз|грузовик|автомобил|колонн|motorized|motoris|motoriza|truck|lorry|lorries");
            F("mechanized","Механизация","Mechanization",3,"mechanization","механизи|механизац|мотопехот|бронетранспорт|mechaniz|mechanis|mechanized infantry|mechanised infantry|armored personnel|armoured personnel");
            G("defence","Оборона","Defense",3,"resolve","оборон|защит|сопротивлени|стойкост|defen|resistance|protection|hold the line");
            G("fortify_city","Укрепления","Fortifications",3,"resolve","фортификац|укреплен|крепост|бастион|форт|fortress|fortify|fortific|bunker|bastion");
            G("cavalry","Кавалерия","Cavalry",3,"","кавалер|конниц|казач|cavalry|cossack|horsemen");

            G("air_doctrine","Воздушная доктрина","Air doctrine",4,"aviation","воздушн|авиационная доктр|ввс|air doctrine|air superiority|aerial doctrine");
            G("build_airforce","Военная авиация","Air force",4,"pilots aviation","авиац|эскадрил|авиаполк|авиагрупп|air force|aviation|squadron|air wing|airforce");
            F("pilot_training","Подготовка лётчиков","Pilot training",4,"pilots","пилот|летчик|летная школ|полеты|pilot|flight school|pilot training|flying school");
            F("flight_instructors","Лётные инструкторы","Flight instructors",4,"pilots","инструктор|аэроклуб|летной школ|курсант|flight instructor|flying club|flight cadet");
            G("air_production","Авиазаводы","Aircraft factories",4,"aircraft","авиазавод|авиастро|авиапром|самолетостро|крылья|aircraft factor|aircraft production|airframe|aircraft industry");
            F("air_bases","Авиабазы","Air bases",4,"airbase","аэродром|авиабаз|взлетн|авиационная база|airbase|airfield|air base|runway|aerodrome");
            G("air_fighter","Истребители","Fighters",4,"aircraft","истребител|воздушный бой|fighter|air combat|dogfight");
            G("air_fighter2","Перехватчики","Interceptors",4,"light_air","перехват|легкая авиаци|легких самолет|interceptor|intercept|light aircraft");
            G("air_bomber","Бомбардировщики","Bombers",4,"aircraft","бомбардиров|бомбов|бомбомет|bomber|bombing|air raid");
            F("long_range_aircraft","Дальняя авиация","Long-range aviation",4,"aircraft","дальняя авиац|дальнего действ|дальние вылет|long range aircraft|long range aviation|long range bomber");
            G("air_naval_bomber","Морская авиация","Naval aviation",5,"","морская авиац|морской авиац|гидросамол|торпедонос|морские разведчик|naval aviation|naval bomber|seaplane|torpedo bomber|maritime patrol");
            G("CAS","Штурмовая авиация","Close air support",4,"light_air","штурмовик|непосредственн|воздушная поддержк|close air support|ground attack|cas ");
            F("jet_planes","Реактивные самолёты","Jet aircraft",4,"","реактивн|турбореактив|jet|jet fighter|jet engine");
            G("radar","Радиолокация","Radar",4,"electronics","радиолок|радар|рлс|radar|early warning|radar station");

            G("construct_naval_dockyard","Верфи","Dockyards",5,"dockyard","верф|судостро|стапел|док |доки|shipyard|dockyard|dry dock|shipbuilding|slipway");
            G("navy_doctrines_tactics","Морская доктрина","Naval doctrine",5,"navy","морская доктр|морскую доктр|эскадр |штаб флота|штаб черноморского|штаб балтийского|штаб северного|штаб тихоокеанского|морской штаб|вмф|navy|naval doctrine|naval staff|admiralty|naval tactics");
            F("naval_discipline","Подготовка моряков","Sailor training",5,"crews","матрос|моряк|экипаж|морская школ|флотск|sailor|crew|seamanship|naval school");
            F("large_navy","Большой флот","Grand fleet",5,"navy crews","флот|корабл|морск|fleet|grand fleet|warship|large navy");
            F("merchant_fleet","Торговый флот","Merchant fleet",5,"crews","торговый флот|судоходств|торговых судов|пароход|merchant fleet|merchant marine|merchant ship|shipping");
            G("navy_submarine","Подводные лодки","Submarines",5,"submarines","подводн|подводный флот|подводные лодк|подлод|субмарин|submarine|u boat|undersea fleet");
            G("wolf_pack","Подводные группы","Wolf packs",5,"submarines","волчь|охота на конво|перехват конво|рейдер|wolfpack|wolf pack|convoy raiding|raider");
            G("navy_anti_submarine","Противолодочная оборона","Anti-submarine warfare",5,"ships","противолод|поиск подлод|охота на подлодки|anti submarine|submarine hunter|depth charge");
            G("navy_battleship","Линкоры","Battleships",5,"ships","линкор|линейн|надводн|battleship|dreadnought|surface fleet");
            G("navy_carrier","Авианосцы","Aircraft carriers",5,"ships","авианос|палубн|carrier|flight deck|aircraft carrier");
            G("navy_cruiser","Крейсеры","Cruisers",5,"ships","крейсер|cruiser|battlecruiser|heavy cruiser");
            F("destroyer","Эсминцы","Destroyers",5,"ships","эсмин|минонос|destroyer|torpedo boat|destroyer flotilla");
            F("escort_efficiency","Сопровождение конвоев","Convoy escorts",5,"crews","эскорт|конво|караван|escort|convoy|merchant escort");
            G("amphibious_assault","Морской десант","Amphibious assault",5,"","десант|высадк|морская пехот|marine |marines|naval invasion|amphibious|beachhead|landing force");
        }

        public static bool Valid(string code){
            return String.IsNullOrEmpty(code) || Catalog.ContainsKey(code);
        }
        static string Words(string text){
            return " "+Breaks.Replace((text??"").ToLowerInvariant().Replace('ё','е')," ")+" ";
        }
        static int Match(Entry entry,string text){
            int best=0;
            foreach(var key in entry.Stems)
                if(key.Length>best && text.IndexOf(key,StringComparison.Ordinal)>=0)best=key.Length;
            return best;
        }
        static string Choose(Focus node,int group,string role,Dictionary<string,int> used,int index){
            if(node==null)throw new ArgumentNullException("node");
            if(!String.IsNullOrEmpty(node.Icon)){
                if(!Valid(node.Icon))throw new InvalidDataException(Lang.T("Неизвестный значок фокуса.","Unknown focus icon."));
                return node.Icon;
            }
            string reward=node.Reward??"",favorite="goal_generic_national_unity";
            if(ModWriter.Rewards.ContainsKey(reward) || Extras.Rewards.ContainsKey(reward))
                favorite=reward=="crews"?"focus_generic_naval_discipline":ModWriter.DefaultIcon(reward);
            string title=Words(node.Name),desc=Words(node.Desc),purpose=Words(role);
            int high=Int32.MinValue;
            string winner=favorite;
            foreach(var e in Entries){
                int score=e.Code==favorite?12:0;
                if(e.Rewards.Contains(reward))score+=47;
                if(e.Group==group)score+=16;
                int t=Match(e,title),d=Match(e,desc),r=Match(e,purpose);
                if(t>0)score+=155+Math.Min(45,t*3)+(t>=12?65:0);
                if(d>0)score+=58+Math.Min(16,d);
                if(r>0)score+=32;
                int last;
                if(used!=null && used.TryGetValue(e.Code,out last)){
                    int gap=index-last;
                    score-=gap==1?130:gap==2?86:gap==3?62:gap<=6?34:gap<=12?12:3;
                }
                if(score>high){high=score;winner=e.Code;}
            }
            return winner;
        }
        public static string Pick(Focus node){return Choose(node,-1,null,null,0);}
        public static void Assign(Plan p){
            if(p==null || p.Nodes==null)throw new ArgumentNullException("p");
            var graph=p.LayoutInfo();
            var used=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=0;i<p.Nodes.Count;i++){
                int group=graph==null?i/Math.Max(1,p.N()):graph[i].Group;
                if(p.Paths==0)group=group==1?0:group==2?3:group==3?2:group;
                var node=p.Nodes[i];
                string code=Choose(node,group,graph==null?null:graph[i].Role,used,i);
                if(String.IsNullOrEmpty(node.Icon))node.Icon=code;
                used[code]=i;
            }
        }
    }
}
