using System.Collections.Generic;
using UnityEngine;
using VampireSurvivors.Objects.Characters;

namespace StarDragon
{
    /// <summary>
    /// Efeito da execução: uma estrela cai sobre o inimigo e abre um anel de luz.
    /// Limitado para não pesar quando muitas execuções acontecem juntas.
    /// </summary>
    internal static class Fx
    {
        sealed class Shot
        {
            public GameObject StarGo, RingGo, GlowGo;
            public SpriteRenderer Star, Ring, Glow;
            public Vector3 Pos;
            public float T0;
            public bool Evolved, Busy, Painted;
        }

        const int Max = 36, PerFrame = 6;
        const float Fall = 0.16f, Flash = 0.28f;
        static readonly List<Shot> _pool = new List<Shot>();
        static int _thisFrame, _frame;

        public static void Reset()
        {
            foreach (var s in _pool)
            {
                if (s.StarGo != null && !s.StarGo.WasCollected) s.StarGo.SetActive(false);
                if (s.RingGo != null && !s.RingGo.WasCollected) s.RingGo.SetActive(false);
                if (s.GlowGo != null && !s.GlowGo.WasCollected) s.GlowGo.SetActive(false);
                s.Busy = false;
            }
        }

        public static void Execute(EnemyController en, bool evolved)
        {
            if (!StarDragonPlugin.Instance.TintAura.Value) return;
            try
            {
                if (Time.frameCount != _frame) { _frame = Time.frameCount; _thisFrame = 0; }
                if (_thisFrame >= PerFrame) return;
                // estrela azul no Dente, dourada no Olho (arte própria); sem os PNGs, a estrela feita no código
                var art = evolved ? Art.StarGold : Art.Star;
                var star = art ?? Aura.Star;
                if (star == null) return;
                // anel do impacto: o anel azul (Dente) ou a moldura dourada (Olho); sem PNG, o anel do Devorador
                var ring = (evolved ? Art.Gold : Art.Ring) ?? Aura.Ring ?? star;
                Shot s = null;
                foreach (var x in _pool) if (!x.Busy) { s = x; break; }
                if (s == null)
                {
                    if (_pool.Count >= Max) return;
                    s = new Shot();
                    s.StarGo = new GameObject("StarDragonExecStar"); Object.DontDestroyOnLoad(s.StarGo);
                    s.Star = s.StarGo.AddComponent<SpriteRenderer>();
                    s.RingGo = new GameObject("StarDragonExecRing"); Object.DontDestroyOnLoad(s.RingGo);
                    s.Ring = s.RingGo.AddComponent<SpriteRenderer>();
                    if (Art.Glow != null)
                    {
                        s.GlowGo = new GameObject("StarDragonExecGlow"); Object.DontDestroyOnLoad(s.GlowGo);
                        s.Glow = s.GlowGo.AddComponent<SpriteRenderer>(); s.Glow.sprite = Art.Glow;
                        s.GlowGo.SetActive(false);
                    }
                    _pool.Add(s);
                }
                if (s.StarGo == null || s.StarGo.WasCollected) { _pool.Remove(s); return; }
                s.Star.sprite = star;
                s.Ring.sprite = ring;
                s.Painted = art == null; // estrela feita no código: é branca e ganha a cor aqui
                var er = en.GetComponentInChildren<SpriteRenderer>();
                if (er != null)
                {
                    s.Star.sortingLayerID = er.sortingLayerID; s.Star.sortingOrder = er.sortingOrder + 20;
                    s.Ring.sortingLayerID = er.sortingLayerID; s.Ring.sortingOrder = er.sortingOrder + 19;
                    if (s.Glow != null) { s.Glow.sortingLayerID = er.sortingLayerID; s.Glow.sortingOrder = er.sortingOrder + 18; }
                    try
                    {
                        if (er.sharedMaterial != null)
                        {
                            s.Star.sharedMaterial = er.sharedMaterial; s.Ring.sharedMaterial = er.sharedMaterial;
                            if (s.Glow != null) s.Glow.sharedMaterial = er.sharedMaterial;
                        }
                    }
                    catch { }
                }
                s.Pos = en.transform.position;
                s.T0 = Time.time;
                s.Evolved = evolved;
                s.Busy = true;
                s.StarGo.SetActive(true);
                s.RingGo.SetActive(false);
                if (s.GlowGo != null && !s.GlowGo.WasCollected) s.GlowGo.SetActive(false);
                _thisFrame++;
            }
            catch { }
        }

        public static void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _pool.Count; i++)
            {
                var s = _pool[i];
                if (!s.Busy) continue;
                if (s.StarGo == null || s.StarGo.WasCollected) { s.Busy = false; continue; }
                float t = now - s.T0;
                var gold = new Color(1f, 0.86f, 0.42f);
                var blue = new Color(0.6f, 0.8f, 1f);
                var col = s.Evolved ? gold : blue;
                // com a arte própria a estrela e o anel já têm cor: só o alfa muda
                var starCol = s.Painted ? col : Color.white;
                var ringCol = s.Painted ? col : Color.white;
                if (t < Fall)
                {
                    float k = t / Fall;
                    s.StarGo.transform.position = new Vector3(s.Pos.x + 0.25f * (1 - k), s.Pos.y + 0.7f * (1 - k), s.Pos.z);
                    float sc = 1.4f + 0.6f * k;
                    s.StarGo.transform.localScale = new Vector3(sc, sc, 1);
                    s.StarGo.transform.rotation = Quaternion.Euler(0, 0, 200f * k);
                    s.Star.color = new Color(1, 1, 1, 0.6f + 0.4f * k);
                }
                else if (t < Fall + Flash)
                {
                    float k = (t - Fall) / Flash;
                    if (!s.RingGo.activeSelf) s.RingGo.SetActive(true);
                    s.StarGo.transform.position = s.Pos;
                    float sc = 2f * (1 - k) + 0.3f;
                    s.StarGo.transform.localScale = new Vector3(sc, sc, 1);
                    s.Star.color = new Color(starCol.r, starCol.g, starCol.b, 1 - k);
                    s.RingGo.transform.position = s.Pos;
                    float ringWorld = 0.08f + 0.32f * k; // raio do anel no mundo
                    var e = s.Ring.sprite != null ? s.Ring.sprite.bounds.extents : Vector3.one;
                    float rs = ringWorld / Mathf.Max(0.0001f, Mathf.Max(e.x, e.y));
                    s.RingGo.transform.localScale = new Vector3(rs, rs, 1);
                    s.Ring.color = new Color(ringCol.r, ringCol.g, ringCol.b, 0.8f * (1 - k));
                    if (s.Glow != null && s.GlowGo != null && !s.GlowGo.WasCollected)
                    {
                        // brilho suave por baixo: abre rápido e apaga
                        if (!s.GlowGo.activeSelf) s.GlowGo.SetActive(true);
                        s.GlowGo.transform.position = s.Pos;
                        float glowWorld = 0.18f + 0.22f * k;
                        var ge = s.Glow.sprite.bounds.extents;
                        float gs = glowWorld / Mathf.Max(0.0001f, Mathf.Max(ge.x, ge.y));
                        s.GlowGo.transform.localScale = new Vector3(gs, gs, 1);
                        var gc = s.Evolved ? new Color(1f, 0.9f, 0.65f) : Color.white;
                        s.Glow.color = new Color(gc.r, gc.g, gc.b, 0.55f * (1 - k) * (1 - k));
                    }
                }
                else
                {
                    s.StarGo.SetActive(false);
                    s.RingGo.SetActive(false);
                    if (s.GlowGo != null && !s.GlowGo.WasCollected) s.GlowGo.SetActive(false);
                    s.Busy = false;
                }
            }
        }
    }
}
