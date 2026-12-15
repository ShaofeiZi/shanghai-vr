#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ShanghaiVR.EditorTools
{
    public static class ShanghaiPeriodSigns
    {
        private const string Folder = "Assets/ShanghaiVR/Settings/Materials";
        private const string Atlas = "Assets/ShanghaiVR/Textures/props/period-signs.png";
        private static readonly Material[] Plates = new Material[16];
        private static Material AmberTube;
        private static Material CrimsonTube;
        private static Material ForgedIron;

        public static void Dress(Transform route, int s, int b, Material wood, List<MeshFilter> batch)
        {
            // One or two signs on an appropriate shopfront. A self-supporting corner post
            // is used only where an exterior wall is too far from the pedestrian pavement.
            int marker = s == 0 && b == 3 ? 0 : s == 1 && b == 3 ? 1 : s == 4 && b == 0 ? 2 :
                s == 5 && b >= 2 ? 3 : s == 7 && (b == 1 || b == 3) ? 4 :
                s == 8 && b != 0 ? 5 : s == 3 && b == 3 ? 6 : s == 1 && b == 1 ? 7 : -1;
            bool shops = s == 0 || s == 1 || (s == 4 && b < 3) || (s == 10 && b == 0) ||
                (s == 12 && b < 3) || (s == 13 && b < 3) || (s == 3 && b == 0);
            if (marker < 0 && !shops) return;
            Physics.SyncTransforms();
            if (shops)
            {
                int printed = s == 0 && (b == 0 || b == 2) ? 8 : s == 4 && b == 1 ? 14 : 9 + (s+2*b)%5;
                int side = b % 2 == 0 ? -1 : 1;
                const float top = 5.8f;
                var pos = new Vector3(side*7.4f, top, -7f-b);
                var hit = Wall(route, pos, Vector3.right*side, 18f);
                if (hit.HasValue)
                {
                    pos = route.InverseTransformPoint(hit.Value.point);
                    // StreetBay's WallBlocker is inset 0.30m behind the visual facade piers/shutters.
                    if (hit.Value.collider.name == "WallBlocker") pos -= Vector3.right * (side * 0.34f);
                }
                else
                    Block(route,"Pavement sign post",pos-Vector3.up*(top/2),new Vector3(.11f,top,.11f),wood,batch);
                Block(route,"Projecting timber bracket",pos-Vector3.right*side*.68f,new Vector3(1.55f,.12f,.14f),wood,batch);
                var centre = pos + new Vector3(-side*.92f,-1.52f,0);
                Block(route,"Shop sign backing",centre,new Vector3(.84f,2.95f,.10f),wood,batch);
                Print(route,centre+Vector3.forward*.055f,new Vector2(.80f,2.90f),printed,batch);
                AmberTube = PeriodMaterial(AmberTube,"PeriodNeon_Amber",new Color(.52f,.19f,.035f),
                    new Color(1f,.48f,.10f)*1.45f,.28f,.38f);
                CrimsonTube = PeriodMaterial(CrimsonTube,"PeriodNeon_Crimson",new Color(.26f,.025f,.018f),
                    new Color(.72f,.055f,.025f)*1.20f,.24f,.40f);
                ForgedIron = PeriodMaterial(ForgedIron,"PeriodWroughtIron",new Color(.055f,.065f,.062f),
                    Color.black,.72f,.48f);
                // Thin 1937 golden-amber uprights and lacquer-red cross tubes frame, never cover, the enamel lettering.
                foreach (float edge in new[]{-1f,1f})
                {
                    NeonTube(route,"Warm-amber vertical neon border",centre+new Vector3(edge*.435f,0,.088f),
                        .018f,2.96f,AmberTube,batch,false);
                    NeonTube(route,"Antique-crimson horizontal neon border",centre+new Vector3(0,edge*1.485f,.088f),
                        .018f,.90f,CrimsonTube,batch,true);
                }
                Block(route,"Wrought-iron sign wall cleat",pos+new Vector3(0,-.14f,.025f),
                    new Vector3(.14f,.48f,.16f),ForgedIron,batch);
                IronBar(route,"Wrought-iron diagonal sign brace",pos+new Vector3(0,-.52f,-.035f),
                    centre+new Vector3(0,1.34f,-.035f),.04f,ForgedIron,batch);
                ScrolledBracket(route,new Vector3(centre.x+side*.64f,pos.y-.21f,centre.z+.085f),side,ForgedIron,batch);
            }
            if (marker >= 0)
            {
                var start = new Vector3(0,5.6f,-7f);
                var hit = Wall(route,start,Vector3.back,57f);
                Vector3 centre;
                float w;
                if (hit.HasValue && hit.Value.distance>14f)
                {
                    string hitName = hit.Value.collider.name;
                    string parentName = hit.Value.collider.transform.parent != null ? hit.Value.collider.transform.parent.name : "";
                    bool isBay = hitName == "WallBlocker" || parentName.StartsWith("ShikumenBay_");
                    bool isPlasterBay = parentName.Contains("ShikumenBay_Plaster");
                    // Sit on a solid masonry frieze/spandrel band with zero window overlap and stand proud of facade trim.
                    float standOff = isBay ? 0.50f : 0.28f;
                    centre = route.InverseTransformPoint(hit.Value.point) + Vector3.forward * standOff;
                    if (isPlasterBay)
                    {
                        // Solid plaster attic band above 2nd-floor windows (y=6.55..8.05)
                        centre.y = 7.22f;
                        w = 4.6f;
                    }
                    else if (isBay)
                    {
                        // Solid spandrel fascia between 2nd & 3rd floor windows (y=6.02..6.92)
                        centre.y = 6.46f;
                        w = 3.4f;
                    }
                    else
                    {
                        // Solid masonry spandrel between 2nd & 3rd floor windows on Building() facades (y=5.58..6.52)
                        centre.y = 6.05f;
                        w = 3.5f;
                    }
                    foreach (float cleatX in new[] { -w * 0.34f, w * 0.34f })
                        Block(route, "Landmark plaque mount", centre + new Vector3(cleatX, 0f, -standOff * 0.5f),
                            new Vector3(0.14f, 0.14f, standOff), wood, batch);
                }
                else
                {
                    centre = new Vector3(-6.5f,2.75f,-7.6f);
                    w = 3.15f;
                    foreach (float side in new[]{-1.4f,1.4f})
                        Block(route,"Enamel sign standard",centre+new Vector3(side,-1.38f,0),new Vector3(.10f,2.76f,.1f),wood,batch);
                }
                Block(route,"Landmark plaque frame",centre,new Vector3(w,w*.25f,.12f),wood,batch);
                Print(route,centre+Vector3.forward*.066f,new Vector2(w-.06f,w*.25f-.04f),marker,batch);
            }
        }

        private static Material PeriodMaterial(Material cached,string name,Color baseColor,Color emission,
            float metallic,float smoothness)
        {
            if (!cached)
            {
                Directory.CreateDirectory(Folder);
                string path=$"{Folder}/{name}.mat";
                cached=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!cached) { cached=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(cached,path); }
            }
            cached.shader=Shader.Find("Universal Render Pipeline/Lit");
            cached.SetColor("_BaseColor",baseColor); cached.SetColor("_EmissionColor",emission);
            cached.SetFloat("_Metallic",metallic); cached.SetFloat("_Smoothness",smoothness);
            if (emission.maxColorComponent>0) cached.EnableKeyword("_EMISSION"); else cached.DisableKeyword("_EMISSION");
            cached.enableInstancing=true; EditorUtility.SetDirty(cached); return cached;
        }

        private static void NeonTube(Transform route,string label,Vector3 pos,float radius,float length,
            Material mat,List<MeshFilter> batch,bool horizontal)
        {
            var tube=Part(route,label,pos,new Vector3(radius*2,length*.5f,radius*2),mat,PrimitiveType.Cylinder,batch);
            if (horizontal) tube.localRotation=Quaternion.Euler(0,0,90);
        }

        private static void IronBar(Transform route,string label,Vector3 from,Vector3 to,float width,
            Material mat,List<MeshFilter> batch)
        {
            var bar=Part(route,label,(from+to)*.5f,new Vector3(width,width,Vector3.Distance(from,to)),mat,PrimitiveType.Cube,batch);
            bar.localRotation=Quaternion.LookRotation(to-from);
        }

        private static void ScrolledBracket(Transform route,Vector3 centre,int side,Material mat,List<MeshFilter> batch)
        {
            Vector3 previous=centre+new Vector3(side*.16f,0,0);
            for (int i=1;i<=6;i++)
            {
                float t=i/6f, angle=t*Mathf.PI*1.55f, radius=.16f-.085f*t;
                Vector3 next=centre+new Vector3(side*Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius,0);
                IronBar(route,"Wrought-iron scrolled sign bracket",previous,next,.025f,mat,batch);
                previous=next;
            }
        }

        private static RaycastHit? Wall(Transform route,Vector3 pos,Vector3 direction,float range)
        {
            foreach (var hit in Physics.RaycastAll(route.TransformPoint(pos),direction,range,~0,QueryTriggerInteraction.Ignore)
                .OrderBy(h=>h.distance))
                if (hit.collider.transform.IsChildOf(route) && Vector3.Dot(hit.normal,-direction) > .7f) return hit;
            return null;
        }

        private static void Block(Transform route,string label,Vector3 pos,Vector3 scale,Material mat,List<MeshFilter> batch)
            => Part(route,label,pos,scale,mat,PrimitiveType.Cube,batch);

        private static void Print(Transform route,Vector3 pos,Vector2 size,int index,List<MeshFilter> batch)
        {
            if (!Plates[index])
            {
                Directory.CreateDirectory(Folder);
                string path=$"{Folder}/PeriodEnamel_{index:00}.mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat) { mat=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat,path); }
                var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
                if (!tex) throw new FileNotFoundException(Atlas);
                bool horizontal=index<8;
                Vector2 scale=horizontal? new Vector2(.5f,.125f):new Vector2(.125f,.5f);
                Vector2 offset=horizontal? new Vector2((index%2)*.5f,1-(index/2+1)*.125f):new Vector2((index-8)*.125f,0);
                mat.SetTexture("_BaseMap",tex); mat.SetTextureScale("_BaseMap",scale); mat.SetTextureOffset("_BaseMap",offset);
                mat.SetFloat("_Smoothness",.32f); mat.SetFloat("_Metallic",.08f); mat.enableInstancing=true;
                mat.EnableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap",tex); mat.SetColor("_EmissionColor",Color.white*.12f);
                EditorUtility.SetDirty(mat); Plates[index]=mat;
            }
            var face=Part(route,"Painted period lettering",pos,new Vector3(size.x,size.y,1),Plates[index],PrimitiveType.Quad,batch);
            face.localRotation=Quaternion.Euler(0,180,0);
        }

        private static Transform Part(Transform root,string label,Vector3 pos,Vector3 scale,Material mat,
            PrimitiveType shape,List<MeshFilter> batch)
        {
            var g=GameObject.CreatePrimitive(shape); g.name=label; g.transform.SetParent(root,false);
            g.transform.localPosition=pos; g.transform.localScale=scale;
            Object.DestroyImmediate(g.GetComponent<Collider>()); g.GetComponent<Renderer>().sharedMaterial=mat;
            batch.Add(g.GetComponent<MeshFilter>()); return g.transform;
        }
    }
}
#endif
