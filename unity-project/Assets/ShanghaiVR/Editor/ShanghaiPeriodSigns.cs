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
                if (hit.HasValue) pos = route.InverseTransformPoint(hit.Value.point);
                else
                    Block(route,"Pavement sign post",pos-Vector3.up*(top/2),new Vector3(.11f,top,.11f),wood,batch);
                Block(route,"Projecting timber bracket",pos-Vector3.right*side*.68f,new Vector3(1.55f,.12f,.14f),wood,batch);
                var centre = pos + new Vector3(-side*.92f,-1.52f,0);
                Block(route,"Shop sign backing",centre,new Vector3(.84f,2.95f,.10f),wood,batch);
                Print(route,centre+Vector3.forward*.055f,new Vector2(.80f,2.90f),printed,batch);
            }
            if (marker >= 0)
            {
                var start = new Vector3(0,5.6f,-7f);
                var hit = Wall(route,start,Vector3.back,57f);
                Vector3 centre;
                if (hit.HasValue && hit.Value.distance>14f) centre=route.InverseTransformPoint(hit.Value.point)+Vector3.forward*.15f;
                else
                {
                    centre = new Vector3(-6.5f,2.75f,-7.6f);
                    foreach (float side in new[]{-1.4f,1.4f})
                        Block(route,"Enamel sign standard",centre+new Vector3(side,-1.38f,0),new Vector3(.10f,2.76f,.1f),wood,batch);
                }
                float w = centre.y > 5 ? 6.8f : 3.15f;
                Block(route,"Landmark plaque frame",centre,new Vector3(w,w*.25f,.12f),wood,batch);
                Print(route,centre+Vector3.forward*.066f,new Vector2(w-.06f,w*.25f-.04f),marker,batch);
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
