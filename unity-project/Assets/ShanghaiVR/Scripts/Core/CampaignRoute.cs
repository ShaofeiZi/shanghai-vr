using System;

namespace ShanghaiVR
{
    [Flags]
    public enum RouteFeature
    {
        None = 0, Barrel = 1, Supply = 2, Civilian = 4, Hostage = 8, Truck = 16,
        Motorbike = 32, Boat = 64, Mount = 128, CarRide = 256, CarBlast = 512,
        Drop = 1024, Vault = 2048, Lab = 4096, Duel = 8192
    }

    public readonly struct RouteBeat
    {
        public readonly string Place, Action, After;
        public readonly RouteFeature Features;
        public RouteBeat(string place, string action, string after, RouteFeature features)
        { Place = place; Action = action; After = after; Features = features; }
    }

    // Authored stop order and encounter sources: CAMPAIGN_REFERENCE.md §§2–7.
    // Coordinates, subdivision into four playable stops, and new captions are VR adaptations.
    public static class CampaignRoute
    {
        public const int Count = 4;
        private const RouteFeature B = RouteFeature.Barrel, S = RouteFeature.Supply, C = RouteFeature.Civilian,
            H = RouteFeature.Hostage, T = RouteFeature.Truck, M = RouteFeature.Motorbike, W = RouteFeature.Boat,
            G = RouteFeature.Mount, R = RouteFeature.CarRide, X = RouteFeature.CarBlast, D = RouteFeature.Drop,
            V = RouteFeature.Vault, L = RouteFeature.Lab, F = RouteFeature.Duel, N = RouteFeature.None;
        private static RouteBeat P(string place, string action, string after, RouteFeature features = N)
            => new RouteBeat(place, action, after, features);

        private static readonly RouteBeat[,] Stops =
        {
            { P("黄浦巷口", "车停在夜街。沿路灯向电报公司赶去。", "街口的枪声惊动了楼上。"),
              P("油桶街角", "穿过街角，留意散落的补给。", "通往电报公司的巷道打开了。", B|S),
              P("电报巷楼下", "台阶旁的女子正要过街。注意楼上的投弹手。", "报务员开始向外呼救。", C|D),
              P("大北电报公司", "增援卡车停在门前，持刀军官下车。", "电报发出。新的消息指向汇丰银行。", T) },
            { P("银行后街", "浪人拦住了行人，先护她通过。", "沿街的汽车挡住去路。", C),
              P("轿车路障", "轿车旁有动静，浪人正要冲出。", "烟尘后露出银行的矮墙。", X),
              P("银行侧巷", "上方有敌人跃下，押送队从巷口经过。", "人质脱险，追到银行正门。", D|H),
              P("汇丰银行门廊", "军官在门前掩体间出没。", "残部退入大厅，银行员工仍在里面。", S) },
            { P("银行大厅", "柱列间有平民跑出。", "柜台后传来呼救。", C),
              P("柜台内侧", "挟持者躲在员工身后。", "第一批员工离开柜台。", H),
              P("楼梯转角", "留意高处跃下的浪人和可打碎的花盆。", "通往地下金库的门已经打开。", D|S),
              P("金库铁门", "救出被押在金库前的员工。", "黄金保住了。运金援军还不知道银行失守。", V|H) },
            { P("银行外的夜街", "运金车队驶过银行，跟到河边货场。", "车队驶向仓库。", M|T),
              P("水塔货场", "车顶和水塔上下都有敌人。", "仓库里传来脚步声。", T|D),
              P("装卸仓库", "浪人从货堆间围上来。", "河面出现运输船的灯火。", S),
              P("运金船泊位", "船队靠岸。倒下的龟田还可能再起。", "运金船被截住。下一批捐款正运往中国银行。", W) },
            { P("中国银行卸货口", "侨胞的捐款刚到，守住卸货口。", "敌人从附近据点派出援兵。", T),
              P("银行侧街", "民居上方出现投弹手。", "通向据点的街巷仍有敌人。", D|B),
              P("据点外巷", "当心携带炸药冲近的人。", "前面就是据点入口。", B|S),
              P("据点箱阵", "军官借木箱遮掩，控制着增援。", "据点虽破，侨胞却已被转移到跑马场。", T) },
            { P("跑马场屋顶", "从高处寻找掳走侨胞的车队。", "装甲车辆逼近地面阵地。"),
              P("路口机枪阵地", "守军试图占用路边的固定机枪。", "摩托化增援从街道冲来。", G|M),
              P("跑马场看台", "穿过看台与赛道，追上押送队。", "大楼前有人被押过街道。", M|S),
              P("会所门前", "护送移动的人质通过大楼前。", "还有侨胞被带往一处秘密基地。", H) },
            { P("工厂街口", "摩托与军官卡车进入工厂街。", "车队的来路通向基地。", M|T),
              P("基地外墙", "屋顶与地面同时来敌，箱边留有轻机枪。", "越过外墙，发现第一批被押人员。", D|S),
              P("第一处押送点", "掩护第一批侨胞撤离。", "第二批侨胞还在装车区。", H),
              P("基地装车区", "释放第二批人质，拦住卡车追兵。", "负责人已被转移，目的地是联合教堂。", H|T|B) },
            { P("教堂近路", "从油桶街口赶往教堂。", "钟楼已经能从屋顶间望见。", B),
              P("教堂侧门", "沿侧门进入，辨认经过的平民。", "被扣押的人就在礼拜堂。", C),
              P("礼拜堂内", "救出负责人，撤离后领取火箭筒。", "教堂外响起装甲车辆的引擎声。", H|S),
              P("教堂外广场", "两辆装甲车和步兵挡住撤离路线。", "捐款人员脱险，下一站是白渡桥。", S) },
            { P("苏州河岸", "河船和船上油桶进入视野。", "从河岸转向桥头。", W|B),
              P("白渡桥桥头", "留意争夺固定机枪的敌人。", "桥头火力被压下，可以上桥。", M|G),
              P("桥面桁架", "穿过钢桁架，到桥另一端。", "桥外楼房传来声响。", D|M),
              P("桥外防御工事", "以桥头固定火力对付装甲增援。", "白渡桥已控制，使馆区的入口敞开。", G|S) },
            { P("使馆区入口", "卡车停在油桶旁。", "护栏后通往使馆街道。", T|B),
              P("使馆园亭", "园亭中有人开火，注意近处冲来的敌人。", "沿庭园进入灰楼前的街道。", C),
              P("灰楼街口", "楼上投弹，地面还有逼近的浪人。", "使馆门外出现装甲增援。", D|B),
              P("使馆门楼", "击退装甲车，守住面前街道。", "敌方浪人集团的据点藏在民宅中。", S) },
            { P("民宅外街", "摩托与运送浪人的车辆驶来。", "跟住车队，找到据点小门。", M|T),
              P("民宅小门", "先出来的是平民，让他离开。", "小门后是神道盟的院落。", C),
              P("浪人内院", "院内还有普通浪人和补给。", "练武台上有人等待交手。", S),
              P("练武台", "三位新阴流高手依次出场。", "据点清除。俱乐部的异响需要查明。") },
            { P("俱乐部门口", "平民先穿过门口，守门军官随后出现。", "门廊通向俱乐部花园。", C),
              P("俱乐部花园", "沿花园观察车辆与追来的守军。", "异响来自花园一侧的房间。", T),
              P("浴室与实验房", "穿过浴室，调查里面的实验。", "生化兵正向俱乐部广场聚集。", L|S),
              P("俱乐部广场", "外围之后还有两个生化头目。", "日军增援已登陆，华成龙接到追击任务。", L) },
            { P("追击起点", "先步行打开通往车辆的道路。", "追击车辆已经就位。", B),
              P("登车街口", "登上车厢，留意路边快速现身的敌人。", "车辆驶出路口。", R),
              P("沿街追逐", "沿路油桶、补给和追兵一同进入射界。", "前方街口被敌方车辆封住。", R|M|B|S),
              P("车队交汇口", "应对两侧追来的车队。", "摩托化增援向小镇集结，先阻断追兵。", R|T|B) },
            { P("小镇街口", "平民先行，随后才是摩托化援兵。", "前方有一处机枪阵地。", C|M),
              P("街角机枪位", "忍者在阵地附近短暂试探。", "他退进小镇深处。", G|M),
              P("小镇后巷", "穿过后巷，留意暗器和补给。", "忍者在前方分出数个身影。", S),
              P("忍者阵地", "辨认分身，等待本体进攻。", "追兵已断，目标进入司令部。", G) },
            { P("司令部池边", "沿池岸迎击装甲与运兵车辆。", "高台上的敌人正在集结。", T),
              P("司令部高台", "高处和楼内都有守军。", "沿长廊进入内侧工事。", D),
              P("长廊防御工事", "夺下固定机枪阵地。", "广场传来重型车辆的引擎声。", G|S),
              P("司令部广场", "击毁赶来阻拦的九七式坦克。", "司令部里没有长谷川清。他已撤回私人官邸。", G|S) },
            { P("官邸门前", "军官与敢死队掩护撤退。", "门庭里的忍者露出身影。", T),
              P("官邸前庭", "忍者集群护住红衣首领服部千军。", "服部退向内庭。", D),
              P("官邸回廊", "沿回廊追上护卫，小心再次来袭。", "最后一层护卫就在内庭。", S),
              P("内庭与官邸里间", "在内庭迎战服部，再进里间寻找长谷川清。", "决斗结束。华成龙的上海行动至此落幕。", F) }
        };

        public static RouteBeat Get(int stage, int beat) => Stops[stage, beat];
        public static bool Has(int stage, int beat, RouteFeature flag) => (Get(stage, beat).Features & flag) != 0;
        public static float Z(int stage, int beat) => GameSimulation.Stages[stage].RigZ - beat * 96f;
    }
}
