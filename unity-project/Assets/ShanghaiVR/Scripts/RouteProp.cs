using UnityEngine;

namespace ShanghaiVR
{
    // One gameplay collider per object; decorative meshes never participate in shot queries.
    public sealed class RouteProp : MonoBehaviour
    {
        public RouteFeature Kind { get; internal set; }
        public bool Consumed { get; internal set; }
        public bool Opened { get; internal set; }
        public int Health { get; internal set; }
        public Collider HitCollider { get; internal set; }
        internal Transform Intact, Remains;
        internal Vector3 Start, Stop, Exit;
        internal float ArriveAt, LeaveAt;
        internal int MaximumHealth;
        internal bool Moving;

        internal void ResetProp(Vector3 position, RouteFeature kind)
        {
            Kind = kind;
            Consumed = Opened = Moving = false;
            Health = MaximumHealth;
            transform.localPosition = position;
            transform.localRotation = Quaternion.identity;
            gameObject.SetActive(true);
            HitCollider.enabled = true;
            Intact.gameObject.SetActive(true);
            if (Remains != null) Remains.gameObject.SetActive(false);
        }

        internal void Consume()
        {
            Consumed = true;
            HitCollider.enabled = false;
            Intact.gameObject.SetActive(false);
            if (Remains != null) Remains.gameObject.SetActive(true);
        }
    }
}
