using UnityEngine;

namespace ShanghaiVR
{
    /// <summary>
    /// Low-overhead, zero-GC wartime atmosphere driver for PICO 4 Ultra (Single-Pass Instanced VR).
    /// Animates unshadowed firelight flicker, rising smoke plumes, low alley haze, and drifting embers
    /// using pre-built MeshRenderer quads so CheckTree and mobile frame budgets stay green.
    /// </summary>
    public sealed class ShanghaiBattleAtmosphere : MonoBehaviour
    {
        public Light[] FireLights;
        public float[] BaseLightIntensities;
        public Color[] BaseLightColors;
        public Transform[] SmokePlumes;
        public Vector3[] SmokeBasePositions;
        public float[] SmokeBaseScales;
        public Transform[] Embers;
        public Vector3[] EmberOrigins;
        public Vector3[] EmberBounds;

        private float _phaseOffset;

        private void Awake()
        {
            _phaseOffset = Mathf.Abs(transform.position.z) * 0.037f;
        }

        private void Update()
        {
            float t = Time.time + _phaseOffset;

            if (FireLights != null)
            {
                int count = FireLights.Length;
                for (int i = 0; i < count; i++)
                {
                    var light = FireLights[i];
                    if (light == null) continue;
                    float baseInt = BaseLightIntensities != null && i < BaseLightIntensities.Length
                        ? BaseLightIntensities[i] : 2.8f;
                    float f = i * 2.13f;
                    float flicker = 0.84f
                        + 0.12f * Mathf.Sin(t * 7.3f + f)
                        + 0.07f * Mathf.Sin(t * 15.1f + f * 1.7f)
                        + 0.04f * Mathf.Sin(t * 27.7f + f * 0.6f);
                    light.intensity = baseInt * flicker;
                    if (BaseLightColors != null && i < BaseLightColors.Length)
                    {
                        Color c = BaseLightColors[i];
                        float warmShift = 0.94f + 0.08f * Mathf.Sin(t * 9.4f + f);
                        light.color = new Color(c.r, Mathf.Clamp01(c.g * warmShift), Mathf.Clamp01(c.b * warmShift));
                    }
                }
            }

            if (SmokePlumes != null && SmokeBasePositions != null)
            {
                int count = Mathf.Min(SmokePlumes.Length, SmokeBasePositions.Length);
                for (int i = 0; i < count; i++)
                {
                    var plume = SmokePlumes[i];
                    if (plume == null) continue;
                    float phase = (t * (0.065f + (i % 3) * 0.014f) + i * 0.29f) % 1f;
                    Vector3 origin = SmokeBasePositions[i];
                    float baseScale = SmokeBaseScales != null && i < SmokeBaseScales.Length ? SmokeBaseScales[i] : 2.2f;
                    float sway = Mathf.Sin(t * 0.45f + i * 1.9f) * 0.42f;
                    plume.localPosition = origin + new Vector3(sway * (0.4f + phase), phase * 2.6f, Mathf.Cos(t * 0.32f + i) * 0.25f);
                    float s = baseScale * (0.78f + phase * 0.48f);
                    plume.localScale = new Vector3(s, s * 1.15f, s);
                }
            }

            if (Embers != null && EmberOrigins != null && EmberBounds != null)
            {
                int count = Mathf.Min(Embers.Length, Mathf.Min(EmberOrigins.Length, EmberBounds.Length));
                for (int i = 0; i < count; i++)
                {
                    var ember = Embers[i];
                    if (ember == null) continue;
                    float speed = 0.13f + (i % 5) * 0.028f;
                    float progress = (t * speed + i * 0.173f) % 1f;
                    Vector3 origin = EmberOrigins[i];
                    Vector3 span = EmberBounds[i];
                    float driftX = Mathf.Sin(t * (1.2f + (i % 4) * 0.35f) + i * 2.3f) * span.x;
                    float driftZ = Mathf.Cos(t * (0.9f + (i % 3) * 0.31f) + i * 1.7f) * span.z;
                    ember.localPosition = origin + new Vector3(driftX, progress * span.y, driftZ);
                    float pulse = 0.55f + 0.45f * Mathf.Sin(t * 8.5f + i * 3.1f);
                    float fade = Mathf.Sin(progress * Mathf.PI);
                    float size = (0.022f + (i % 3) * 0.011f) * pulse * Mathf.Max(0.15f, fade);
                    ember.localScale = new Vector3(size, size, size);
                }
            }
        }
    }
}
