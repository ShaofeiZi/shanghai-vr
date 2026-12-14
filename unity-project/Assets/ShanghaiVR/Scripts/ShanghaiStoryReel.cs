using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ShanghaiVR
{
    // Original animated illustrations for chapter context, not footage from the PC release.
    public sealed class ShanghaiStoryReel : MonoBehaviour
    {
        private Canvas _canvas;
        private Text _caption;
        private Text _credit;
        private RectTransform _car, _boat, _runner;
        private readonly List<GameObject> _drawings = new List<GameObject>();
        private int _chapter = -1;
        private float _clock;
        private GamePhase _phase = (GamePhase)(-1);

        public void Tick(VRPlayerController player, Font font, float delta)
        {
            var sim = player.Sim;
            bool visible = !player.SafetyPaused && (sim.Phase == GamePhase.Ready ||
                sim.Phase == GamePhase.Paused || sim.Phase == GamePhase.Transition || sim.Phase == GamePhase.Won);
            if (!_canvas)
            {
                var root = new GameObject("Chapter story film",typeof(RectTransform),typeof(Canvas));
                root.transform.SetParent(transform,false);
                _canvas = root.GetComponent<Canvas>(); _canvas.renderMode=RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta=new Vector2(640,360);
                root.transform.localScale=Vector3.one*.0013f;
                _caption=MakeText("Chapter caption",font,new Vector2(0,-133),new Vector2(596,78),22);
                _credit=MakeText("Original illustration credit",font,new Vector2(0,160),new Vector2(596,25),14);
                _credit.text="行程影画 · 原创重绘";
            }
            _canvas.gameObject.SetActive(visible);
            if (!visible) return;
            if (_chapter != sim.CurrentStage.Chapter)
            {
                _chapter=sim.CurrentStage.Chapter; _clock=0;
                BuildChapter();
            }
            if (_phase != sim.Phase)
            {
                var head=player.HeadCamera;
                Vector3 forward=Vector3.ProjectOnPlane(head.forward,Vector3.up).normalized;
                if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
                Vector3 position=head.position+forward*1.85f-Vector3.Cross(Vector3.up,forward)*1.08f+Vector3.up*.18f;
                _canvas.transform.SetPositionAndRotation(position,Quaternion.LookRotation(position-head.position,Vector3.up));
            }
            _phase=sim.Phase;
            if(sim.Phase!=GamePhase.Paused) _clock+=delta;
            float travel=Mathf.Repeat(_clock*.12f,1f);
            if(_car) _car.anchoredPosition=new Vector2(Mathf.Lerp(-300,280,travel),-57);
            if(_boat) _boat.anchoredPosition=new Vector2(Mathf.Lerp(270,-280,travel),-46);
            if(_runner) _runner.anchoredPosition=new Vector2(Mathf.Lerp(-170,190,travel),-54);
            string[] labels = {
                "华成龙赶赴电报公司，救出银行员工。\n黄金保住之后，在码头截住运金船。",
                "侨胞被押往跑马场与秘密基地。\n追到联合教堂，救人后迎击装甲援军。",
                "夺下白渡桥，突入使馆区。\n清剿神道盟，再查俱乐部的秘密实验。",
                "车上追击、阻断增援、突破司令部。\n扑空后追入官邸，完成最后的拔枪决斗。"
            };
            _caption.text=labels[_chapter];
            _caption.transform.SetAsLastSibling();
            _credit.transform.SetAsLastSibling();
        }

        private void BuildChapter()
        {
            foreach(var item in _drawings) if(item) Destroy(item);
            _drawings.Clear(); _car=_boat=_runner=null;
            Color ink=new Color(.09f,.13f,.16f),gold=new Color(.84f,.67f,.38f);
            Rect("Sky",Vector2.zero,new Vector2(640,302),new Color(.26f,.31f,.36f));
            Rect("Street",new Vector2(0,-67),new Vector2(640,55),ink);
            for(int i=0;i<6;i++)
            {
                float height=60+(i*37)%78;
                Rect("Old facade",new Vector2(-284+i*111,42-height*.12f),new Vector2(91,height),ink);
                for(int j=0;j<3;j++) Rect("Window",new Vector2(-309+i*111+j*23,62),new Vector2(9,16),gold*.7f);
            }
            if(_chapter==0)
            {
                Rect("Bank",new Vector2(75,37),new Vector2(130,137),gold*.65f);
                for(int x=0;x<4;x++) Rect("Columns",new Vector2(22+x*32,23),new Vector2(12,81),ink);
                _boat=Rect("River boat",new Vector2(250,-46),new Vector2(105,24),gold);
                _boat.SetParent(_canvas.transform,false);
            }
            if(_chapter==1)
            {
                Rect("Church tower",new Vector2(182,78),new Vector2(47,153),gold*.7f);
                Rect("Cross upright",new Vector2(182,156),new Vector2(5,27),gold);
                Rect("Crossbar",new Vector2(182,161),new Vector2(22,5),gold);
                _runner=Rect("Escaping civilian",new Vector2(-150,-54),new Vector2(11,34),gold);
                Rect("Civilian head",new Vector2(0,22),new Vector2(12,12),gold).SetParent(_runner,false);
            }
            if(_chapter==2)
            {
                Rect("Bridge roadway",new Vector2(0,-11),new Vector2(578,11),gold);
                for(int i=0;i<8;i++)
                {
                    var beam=Rect("Bridge lattice",new Vector2(-254+i*72,27),new Vector2(6,87),gold*.8f);
                    beam.localRotation=Quaternion.Euler(0,0,i%2==0?40:-40);
                }
            }
            if(_chapter==3)
            {
                Rect("Residence",new Vector2(180,23),new Vector2(185,110),gold*.6f);
                Rect("Deep timber eaves",new Vector2(180,83),new Vector2(222,15),ink);
                Rect("Second roof",new Vector2(180,42),new Vector2(222,12),ink);
            }
            _car=Rect("Pursuit car",new Vector2(-290,-57),new Vector2(70,24),gold);
            Rect("Cab",new Vector2(0,19),new Vector2(34,16),gold).SetParent(_car,false);
            foreach(int x in new[]{-22,22})Rect("Wheel",new Vector2(x,-17),new Vector2(14,14),ink).SetParent(_car,false);
        }

        private RectTransform Rect(string name,Vector2 position,Vector2 size,Color color)
        {
            var g=new GameObject(name,typeof(RectTransform),typeof(Image));g.transform.SetParent(_canvas.transform,false);
            var r=(RectTransform)g.transform;r.anchoredPosition=position;r.sizeDelta=size;
            g.GetComponent<Image>().color=color;_drawings.Add(g);return r;
        }
        private Text MakeText(string name,Font font,Vector2 position,Vector2 size,int sizePx)
        {
            var g=new GameObject(name,typeof(RectTransform),typeof(Text));g.transform.SetParent(_canvas.transform,false);
            var r=(RectTransform)g.transform;r.anchoredPosition=position;r.sizeDelta=size;
            var t=g.GetComponent<Text>();t.font=font;t.fontSize=sizePx;t.color=new Color(.95f,.86f,.68f);
            t.alignment=TextAnchor.MiddleCenter;return t;
        }
        private void OnDestroy(){if(_canvas)Destroy(_canvas.gameObject);}
    }
}
