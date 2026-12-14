using UnityEngine;

namespace ShanghaiVR
{
    public sealed class CampaignTarget : MonoBehaviour
    {
        public bool Civilian;
        public int StageIndex;
        public GameObject IntactVisual;
        public GameObject DestroyedVisual;
        public Transform ProgressFill;
        public Transform HealthFill;
        public Vector3 EscortStart;
        public Vector3 EscortEnd;

        private Collider _hitCollider;
        private int _maximumHealth = 1;

        private void Awake()
        {
            _hitCollider = GetComponent<Collider>();
        }

        public void ResetVisuals()
        {
            _maximumHealth = 1;
            if (_hitCollider == null) _hitCollider = GetComponent<Collider>();
            if (_hitCollider != null) _hitCollider.enabled = true;
            if (IntactVisual != null) IntactVisual.SetActive(true);
            if (DestroyedVisual != null) DestroyedVisual.SetActive(false);
            if (Civilian) transform.localPosition = EscortStart;
        }

        public void SyncVisuals(float progress, int health, bool complete)
        {
            _maximumHealth = Mathf.Max(_maximumHealth, health);
            bool destroyed = health <= 0;
            if (IntactVisual != null && IntactVisual.activeSelf == destroyed)
                IntactVisual.SetActive(!destroyed);
            if (DestroyedVisual != null && DestroyedVisual.activeSelf != destroyed)
                DestroyedVisual.SetActive(destroyed);
            if (_hitCollider != null) _hitCollider.enabled = !destroyed;
            if (Civilian && !destroyed)
                transform.localPosition = Vector3.Lerp(EscortStart, EscortEnd, Mathf.Clamp01(progress));
            SetFill(ProgressFill, complete ? 1f : progress);
            SetFill(HealthFill, (float)health / _maximumHealth);
        }

        private static void SetFill(Transform fill, float amount)
        {
            if (fill == null) return;
            var scale = fill.localScale;
            scale.x = Mathf.Max(0.001f, Mathf.Clamp01(amount));
            fill.localScale = scale;
        }
    }
}
