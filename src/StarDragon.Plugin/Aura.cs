using System;
using System.Collections.Generic;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects.Weapons;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Visual da área: usa o desenho do Devorador de Almas (evolução do Alho) em cores estelares, girando e pulsando.
    /// O comportamento continua o do Alho (sem cura). O desenho original do Alho fica escondido e serve de medida:
    /// a nossa aura sempre tem exatamente o tamanho da área real (o mesmo raio usado para puxar e contar abates).
    /// </summary>
    internal static class Aura
    {
        sealed class Look
        {
            public GameObject Main, Bg;
            public SpriteRenderer MainR, BgR;
            public float Angle;
            // sentido do Alho (medido) para girar ao contrario
            public float PrevGarlicZ = float.NaN, GarlicSpin;
            // detalhes do Olho
            public GameObject Outer; public SpriteRenderer OuterR;
            public readonly List<GameObject> Stars = new List<GameObject>();
            public readonly List<SpriteRenderer> StarsR = new List<SpriteRenderer>();
            // Olho: dois Dentes orbitando, cada um com seu anel
            public readonly List<GameObject> SatFang = new List<GameObject>(), SatRing = new List<GameObject>();
            public readonly List<SpriteRenderer> SatFangR = new List<SpriteRenderer>(), SatRingR = new List<SpriteRenderer>();
            public float SatSpin;
        }

        static readonly Dictionary<IntPtr, Look> _looks = new Dictionary<IntPtr, Look>();
        static Sprite _ring, _bg;
        public static Sprite Ring { get { FindSoulEater(); return _ring; } }
        public static Sprite Star { get { if (_star == null) _star = MakeStar(); return _star; } }
        static bool _searched;
        static bool _customRing, _customBg; // arte própria (PNGs) no lugar do desenho do Devorador de Almas

        // cores (RGB); o alfa pulsa
        static readonly Color FangMain = new Color(0.42f, 0.62f, 1f), FangBg = new Color(0.22f, 0.18f, 0.62f);
        static readonly Color EyeMain = new Color(0.78f, 0.52f, 1f), EyeBg = new Color(1f, 0.78f, 0.32f);
        // cores para a arte própria (o anel já é azul; o fundo é cinza)
        static readonly Color EyeMainArt = new Color(0.86f, 0.68f, 1f);
        static readonly Color FangBgArt = new Color(0.45f, 0.6f, 1f), EyeBgArt = new Color(0.75f, 0.55f, 1f);

        /// <summary>Raio real da área (independe de rotação ou de o desenho estar escondido).</summary>
        /// <summary>Multiplica o desenho da área (XXI aumenta o raio com o Magnetismo).</summary>
        public static float RadiusMul = 1f;

        public static float Radius(SpriteRenderer rend)
        {
            if (rend == null || rend.sprite == null) return 0;
            var e = rend.sprite.bounds.extents;
            var s = rend.transform.lossyScale;
            return Mathf.Max(Mathf.Abs(e.x * s.x), Mathf.Abs(e.y * s.y));
        }

        public static void Apply(SpriteRenderer garlic, bool evolved, float dt)
        {
            if (garlic == null) return;
            FindSoulEater();
            if (_ring == null)
            {
                // sem o desenho do Devorador: só pinta e gira o do Alho
                garlic.color = Tint(evolved ? EyeMain : FangMain, 0.55f);
                garlic.transform.Rotate(0, 0, 25f * dt);
                return;
            }

            if (!_looks.TryGetValue(garlic.Pointer, out var lk) || lk.Main == null || lk.Main.WasCollected)
            {
                lk = Create(garlic);
                _looks[garlic.Pointer] = lk;
            }

            bool visible = garlic.gameObject.activeInHierarchy;
            garlic.enabled = false; // o Alho fica invisível; a nossa aura toma o lugar
            if (lk.Main.activeSelf != visible) lk.Main.SetActive(visible);
            if (lk.Bg != null && lk.Bg.activeSelf != visible) lk.Bg.SetActive(visible);
            if (!visible) { HideDetails(lk); Satellites(garlic, null, 0, 0); return; }

            float r = Radius(garlic) * RadiusMul;
            Fit(lk.Main.transform, lk.MainR, garlic, r);
            if (lk.Bg != null) Fit(lk.Bg.transform, lk.BgR, garlic, r);

            // gira no sentido oposto ao do Alho (o Alho gira sozinho, mesmo escondido; medimos o sentido dele)
            float gz = garlic.transform.eulerAngles.z;
            if (!float.IsNaN(lk.PrevGarlicZ) && dt > 0) lk.GarlicSpin = Mathf.Lerp(lk.GarlicSpin, Mathf.DeltaAngle(lk.PrevGarlicZ, gz) / dt, 0.05f);
            lk.PrevGarlicZ = gz;
            float dir = lk.GarlicSpin > 1f ? -1f : 1f; // Alho anti-horario (+) => nosso horario (-); sem giro medido: anti-horario

            float spin = (evolved ? 55f : 22f) * dir;
            lk.Angle = (lk.Angle + spin * dt) % 360f;
            lk.Main.transform.rotation = Quaternion.Euler(0, 0, lk.Angle);
            if (lk.Bg != null) lk.Bg.transform.rotation = Quaternion.Euler(0, 0, -lk.Angle * 0.6f);

            float t = Time.time;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * (evolved ? 3.2f : 2f));
            if (_customRing) // o anel novo já vem azul: no Dente fica com a cor original, no Olho puxa para o violeta
                lk.MainR.color = Tint(evolved ? EyeMainArt : Color.white, 0.55f + 0.3f * pulse);
            else
                lk.MainR.color = Tint(evolved ? EyeMain : FangMain, 0.45f + 0.25f * pulse);
            if (lk.BgR != null)
            {
                if (_customBg) // galáxia em cinza: pintada aqui, com opacidade baixa
                    lk.BgR.color = Tint(evolved ? EyeBgArt : FangBgArt, 0.22f + 0.13f * (1f - pulse));
                else
                    lk.BgR.color = Tint(evolved ? EyeBg : FangBg, 0.25f + 0.15f * (1f - pulse));
            }

            if (evolved) EyeDetails(lk, garlic, r, dir, t, pulse);
            else HideDetails(lk);
        }

        // ---------------------------------------------------------------- Olho: anel dourado + estrelas orbitando
        const int StarCount = 7;
        static Sprite _star;

        static void EyeDetails(Look lk, SpriteRenderer garlic, float r, float dir, float t, float pulse)
        {
            var parent = lk.Main.transform.parent;
            if (lk.Outer == null || lk.Outer.WasCollected)
            {
                lk.Outer = new GameObject("StarDragonEyeRing");
                lk.Outer.transform.SetParent(parent, false);
                lk.OuterR = lk.Outer.AddComponent<SpriteRenderer>();
                lk.OuterR.sprite = Art.Gold ?? _ring;
                Copy(garlic, lk.OuterR, 1);
            }
            if (!lk.Outer.activeSelf) lk.Outer.SetActive(true);
            Fit(lk.Outer.transform, lk.OuterR, garlic, r * 1.07f);
            lk.Outer.transform.rotation = Quaternion.Euler(0, 0, -lk.Angle * 0.5f);
            if (Art.Gold != null && lk.OuterR.sprite == Art.Gold) // moldura dourada própria: cor original
                lk.OuterR.color = Tint(Color.white, 0.6f + 0.3f * (1f - pulse));
            else
                lk.OuterR.color = Tint(new Color(1f, 0.85f, 0.4f), 0.22f + 0.2f * (1f - pulse));

            var starSp = Art.StarWhite; // estrela neutra, pintada abaixo (dourada, branca, violeta)
            if (starSp == null) { if (_star == null) _star = MakeStar(); starSp = _star; }
            if (starSp == null) return;
            while (lk.Stars.Count < StarCount)
            {
                var go = new GameObject("StarDragonEyeStar");
                go.transform.SetParent(parent, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = starSp;
                Copy(garlic, sr, 2);
                lk.Stars.Add(go); lk.StarsR.Add(sr);
            }
            Vector3 c = garlic.transform.position;
            float baseWorld = starSp.bounds.size.x;
            var ps = parent != null ? parent.lossyScale : Vector3.one;
            for (int i = 0; i < lk.Stars.Count; i++)
            {
                var go = lk.Stars[i];
                if (go == null || go.WasCollected) continue;
                if (!go.activeSelf) go.SetActive(true);
                float a = (lk.Angle * -0.8f + i * 360f / StarCount) * Mathf.Deg2Rad; // orbita no sentido do Alho
                float rr = r * (0.86f + 0.06f * Mathf.Sin(t * 1.7f + i));
                go.transform.position = new Vector3(c.x + Mathf.Cos(a) * rr, c.y + Mathf.Sin(a) * rr, c.z);
                float tw = 0.5f + 0.5f * Mathf.Sin(t * 4.3f + i * 1.9f); // cintilar
                float size = r * (0.10f + 0.07f * tw);
                float k = size / Mathf.Max(0.0001f, baseWorld);
                go.transform.localScale = new Vector3(k / Mathf.Max(0.0001f, Mathf.Abs(ps.x)), k / Mathf.Max(0.0001f, Mathf.Abs(ps.y)), 1f);
                go.transform.rotation = Quaternion.Euler(0, 0, t * 90f * dir + i * 20f);
                var col = (i % 3) switch { 0 => new Color(1f, 0.88f, 0.45f), 1 => Color.white, _ => new Color(0.8f, 0.6f, 1f) };
                lk.StarsR[i].color = Tint(col, 0.55f + 0.45f * tw);
            }
        }

        static void HideDetails(Look lk)
        {
            if (lk.Outer != null && !lk.Outer.WasCollected && lk.Outer.activeSelf) lk.Outer.SetActive(false);
            foreach (var go in lk.Stars) if (go != null && !go.WasCollected && go.activeSelf) go.SetActive(false);
        }

        /// <summary>Brilho de 4 pontas desenhado em código (15x15).</summary>
        static Sprite MakeStar()
        {
            try
            {
                const int n = 15; const float c = 7f;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = Mathf.Abs(x - c), dy = Mathf.Abs(y - c);
                        float cross = Mathf.Max(0, 1f - Mathf.Min(dx, dy) / 1.1f) * Mathf.Max(0, 1f - Mathf.Max(dx, dy) / 7.5f);
                        float core = Mathf.Max(0, 1f - Mathf.Sqrt(dx * dx + dy * dy) / 2.6f);
                        float a = Mathf.Clamp01(cross + core);
                        tex.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                tex.Apply(false, false);
                tex.filterMode = FilterMode.Point;
                tex.hideFlags = HideFlags.HideAndDontSave;
                var sp = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _keep.Add(tex); _keep.Add(sp);
                return sp;
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Aura estelar (estrela): " + e.Message); return null; }
        }
        static readonly List<Object> _keep = new List<Object>();

        public static void Reset() { _looks.Clear(); }

        /// <summary>Desenha os Dentes que orbitam o Olho (ícone girando + anel do campo). centers null = esconde.</summary>
        /// <param name="eggs">Astrelion Nox: no lugar dos Dentes-cometa, ovos brilhantes girando em volta dele.</param>
        public static void Satellites(SpriteRenderer garlic, Vector3[] centers, float r, float dt, bool eggs = false)
        {
            if (garlic == null || !_looks.TryGetValue(garlic.Pointer, out var lk) || lk.Main == null || lk.Main.WasCollected)
            {
                return;
            }
            int n = centers?.Length ?? 0;
            bool visible = n > 0 && lk.Main.activeSelf;
            var parent = lk.Main.transform.parent;
            if (visible)
            {
                while (lk.SatFang.Count < n)
                {
                    var f = new GameObject("StarDragonSatFang"); f.transform.SetParent(parent, false);
                    var fr = f.AddComponent<SpriteRenderer>(); Copy(garlic, fr, 3);
                    var g = new GameObject("StarDragonSatRing"); g.transform.SetParent(parent, false);
                    var gr = g.AddComponent<SpriteRenderer>(); gr.sprite = _ring; Copy(garlic, gr, 1);
                    lk.SatFang.Add(f); lk.SatFangR.Add(fr); lk.SatRing.Add(g); lk.SatRingR.Add(gr);
                }
            }
            lk.SatSpin = (lk.SatSpin + 240f * dt) % 360f;
            float t = Time.time;
            for (int i = 0; i < lk.SatFang.Count; i++)
            {
                var f = lk.SatFang[i]; var g = lk.SatRing[i];
                if (f == null || f.WasCollected || g == null || g.WasCollected) continue;
                bool on = visible && i < n;
                if (f.activeSelf != on) f.SetActive(on);
                if (g.activeSelf != on) g.SetActive(on);
                if (!on) continue;
                var c = centers[i];
                var fr = lk.SatFangR[i];
                var comet = Art.Comet;
                var egg = eggs ? Nest.EggSprite : null;
                var want = egg ?? comet ?? Injector.FangSprite;
                if (want != null && fr.sprite != want) fr.sprite = want;
                f.transform.position = c;
                if (egg != null && fr.sprite == egg)
                {
                    // ovo do Astrelion: menor que o do ninho, balançando e com brilho azul pulsando
                    FitWorld(f.transform, fr, r * 0.42f);
                    float bob = Mathf.Sin(t * 4f + i * 2.1f);
                    f.transform.position = c + new Vector3(0, bob * r * 0.06f, 0);
                    f.transform.rotation = Quaternion.Euler(0, 0, bob * 12f);
                    float gl = 0.5f + 0.5f * Mathf.Sin(t * 5f + i * 1.7f);
                    fr.color = new Color(0.62f + 0.18f * gl, 0.82f + 0.12f * gl, 1f, 1f);
                    Fit(g.transform, lk.SatRingR[i], garlic, r);
                    g.transform.position = c;
                    g.transform.rotation = Quaternion.Euler(0, 0, lk.SatSpin * 1.5f);
                    lk.SatRingR[i].color = Tint(new Color(0.55f, 0.8f, 1f), 0.45f + 0.3f * gl);
                    continue;
                }
                if (comet != null && fr.sprite == comet)
                {
                    // cometa: a cabeça aponta para onde ele vai e a cauda fica para trás na órbita
                    FitWorld(f.transform, fr, r * 0.6f);
                    var off = c - garlic.transform.position;
                    float ang = Mathf.Atan2(off.y, off.x) * Mathf.Rad2Deg;
                    float sense = StarDragonPlugin.Instance.SatSpeed.Value >= 0 ? 1f : -1f; // anti-horário = +
                    f.transform.rotation = Quaternion.Euler(0, 0, ang + 90f * sense - 90f); // o desenho tem a cabeça para cima
                }
                else
                {
                    FitWorld(f.transform, fr, r * 0.55f);
                    f.transform.rotation = Quaternion.Euler(0, 0, -lk.SatSpin);
                }
                fr.color = Color.white;
                Fit(g.transform, lk.SatRingR[i], garlic, r);
                g.transform.position = c;
                g.transform.rotation = Quaternion.Euler(0, 0, lk.SatSpin * 1.5f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 6f + i * 3.1f);
                lk.SatRingR[i].color = Tint(i == 0 ? new Color(0.55f, 0.75f, 1f) : new Color(0.85f, 0.55f, 1f), 0.45f + 0.3f * pulse);
            }
        }

        /// <summary>Escala para o sprite ter "half" de meia-largura no mundo.</summary>
        static void FitWorld(Transform tr, SpriteRenderer sr, float half)
        {
            if (sr.sprite == null) return;
            var e = sr.sprite.bounds.extents;
            float ext = Mathf.Max(e.x, e.y);
            if (ext <= 0.0001f) return;
            float k = half / ext;
            var ps = tr.parent != null ? tr.parent.lossyScale : Vector3.one;
            tr.localScale = new Vector3(k / Mathf.Max(0.0001f, Mathf.Abs(ps.x)), k / Mathf.Max(0.0001f, Mathf.Abs(ps.y)), 1f);
        }

        static Color Tint(Color c, float a) => new Color(c.r, c.g, c.b, a);

        static void Fit(Transform tr, SpriteRenderer sr, SpriteRenderer garlic, float radius)
        {
            tr.position = garlic.transform.position;
            if (sr.sprite == null) return;
            var e = sr.sprite.bounds.extents;
            float ext = Mathf.Max(e.x, e.y);
            if (ext <= 0.0001f) return;
            float k = radius / ext;
            var parentScale = tr.parent != null ? tr.parent.lossyScale : Vector3.one;
            tr.localScale = new Vector3(k / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)), k / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)), 1f);
        }

        static Look Create(SpriteRenderer garlic)
        {
            var parent = garlic.transform.parent != null ? garlic.transform.parent : garlic.transform;
            var lk = new Look();
            lk.Main = new GameObject("StarDragonAura");
            lk.Main.transform.SetParent(parent, false);
            lk.MainR = lk.Main.AddComponent<SpriteRenderer>();
            lk.MainR.sprite = _ring;
            Copy(garlic, lk.MainR, 0);
            if (_bg != null)
            {
                lk.Bg = new GameObject("StarDragonAuraBg");
                lk.Bg.transform.SetParent(parent, false);
                lk.BgR = lk.Bg.AddComponent<SpriteRenderer>();
                lk.BgR.sprite = _bg;
                Copy(garlic, lk.BgR, -1);
            }
            return lk;
        }

        static void Copy(SpriteRenderer from, SpriteRenderer to, int orderOffset)
        {
            try { if (from.sharedMaterial != null) to.sharedMaterial = from.sharedMaterial; } catch { }
            to.sortingLayerID = from.sortingLayerID;
            to.sortingOrder = from.sortingOrder + orderOffset;
        }

        /// <summary>Pega os desenhos do Devorador de Almas no molde da arma (uma vez).</summary>
        static void FindSoulEater()
        {
            if (_searched) return;
            _searched = true;
            try
            {
                foreach (var f in Resources.FindObjectsOfTypeAll<WeaponFactory>())
                {
                    var w = f?._weapons;
                    if (w == null || !w.ContainsKey(WeaponType.VORTEX)) continue;
                    var v = w[WeaponType.VORTEX]?.TryCast<VortexWeapon>();
                    if (v == null) continue;
                    _ring = v._Renderer != null ? v._Renderer.sprite : null;
                    _bg = v._imageBG != null ? v._imageBG.sprite : null;
                    if (_ring != null) break;
                }
                Mechanics.Log?.LogDebug(_ring != null
                    ? $"Aura estelar: desenho do Devorador de Almas ({_ring.name}{(_bg != null ? " + " + _bg.name : "")})."
                    : "Aura estelar: desenho do Devorador de Almas não encontrado.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Aura estelar: " + e.Message); }
            try
            {
                // arte própria por cima; o que faltar continua com o desenho do jogo
                var ring = Art.Ring; var bg = Art.Bg;
                if (ring != null) { _ring = ring; _customRing = true; }
                if (bg != null) { _bg = bg; _customBg = true; }
                Mechanics.Log?.LogDebug($"Aura estelar: arte própria — anel {(_customRing ? "sim" : "não")}, fundo {(_customBg ? "sim" : "não")}, moldura {(Art.Gold != null ? "sim" : "não")}, cometa {(Art.Comet != null ? "sim" : "não")}.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Aura estelar: " + e.Message); }
        }
    }
}
