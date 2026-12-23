using System;
using System.Collections.Generic;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects.Characters;
using VampireSurvivors.Objects.Pickups;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Instinto Estelar (ninho do Astrelion Nox): ele bota ovos que chocam filhotes dormindo. Cada filhote tem o
    /// mesmo campo do Dente (um segundo centro no sistema de campos da Mechanics) e atrai gemas e moedas, que
    /// seguem direto para o Astrelion. Com o ninho cheio, um relógio corre; no fim, os filhotes acordam e somem.
    ///
    /// Linha do tempo (padrão): 1º ovo aos 20 s; um ovo a cada 30 s até o limite (2; +1 com o Olho; +1 com o
    /// Coração do Ninho no nível 5); cada ovo choca em 20 s; ninho cheio por 120 s. Nos últimos 20 s ele já bota
    /// a próxima ninhada (um ovo a cada 3 s), que choca assim que os atuais vão embora.
    /// </summary>
    internal static class Nest
    {
        const float FirstEgg = 20f;          // o primeiro ovo cai aos 20 s de partida
        const float GemSpeed = 6f;           // velocidade das gemas indo para o filhote (unidades/s)
        const float GemPark = 0.25f;         // distância em que a gema fica parada junto do filhote
        const float GemScan = 0.2f;          // intervalo de releitura das gemas do mapa
        static readonly float[] Weights = { 1f, 0.5f, 0.25f, 0.125f }; // abates no campo do 1º, 2º, 3º e 4º filhote

        sealed class Thing
        {
            public Vector3 Pos;
            public float Left;                // ovo: tempo para chocar
            public int Order;                 // filhote: 0, 1, 2, 3 (ordem em que chocou)
            public GameObject Go, RingGo;
            public SpriteRenderer Sr, RingR;
            public float Phase;
        }

        static StarDragonPlugin P => StarDragonPlugin.Instance;
        static readonly List<Thing> _eggs = new List<Thing>();
        static readonly List<Thing> _pups = new List<Thing>();
        static readonly List<Thing> _fading = new List<Thing>();
        static readonly List<Pickup> _gems = new List<Pickup>();
        static CharacterController _nox;
        static float _nextEgg = FirstEgg, _nestLeft = -1f, _nextGemScan, _fadeT;
        static bool _gemFailed;
        static int _diagTotal, _diagCount;
        static float _diagNext;
        static Sprite _eggSprite, _pupSprite;

        // ------------------------------------------------------------ arte
        public static void Load(string dir)
        {
            _eggSprite = Make(dir, "ovo_estelar.png");
            _pupSprite = Make(dir, "filhote_dormindo.png");
        }

        static Sprite Make(string dir, string file)
        {
            try
            {
                var path = System.IO.Path.Combine(dir ?? ".", file);
                if (!System.IO.File.Exists(path)) { Mechanics.Log?.LogWarning("Ninho: arte não encontrada: " + path); return null; }
                var px = Png.Decode(System.IO.File.ReadAllBytes(path), out int w, out int h);
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int o = ((h - 1 - y) * w + x) * 4;
                        tex.SetPixel(x, y, new Color(px[o] / 255f, px[o + 1] / 255f, px[o + 2] / 255f, px[o + 3] / 255f));
                    }
                tex.Apply(false, false);
                tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
                tex.hideFlags = HideFlags.HideAndDontSave;
                var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sp.name = "stardragon_" + System.IO.Path.GetFileNameWithoutExtension(file);
                sp.hideFlags = HideFlags.HideAndDontSave;
                return sp;
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Ninho: " + file + ": " + e.Message); return null; }
        }

        public static Sprite EggSprite => _eggSprite;
        public static Sprite PupSprite => _pupSprite;

        // ------------------------------------------------------------ estado da partida
        public static void Reset()
        {
            foreach (var t in _eggs) Destroy(t);
            foreach (var t in _pups) Destroy(t);
            foreach (var t in _fading) Destroy(t);
            _eggs.Clear(); _pups.Clear(); _fading.Clear(); _gems.Clear();
            _nox = null; _nextEgg = FirstEgg; _nestLeft = -1f; _nextGemScan = 0; _mobSpeed = -1f; _mobLast.Clear(); _diagCount = 0; _diagNext = 0; _gemFailed = false;
        }

        static int Limit(CharacterController nox)
        {
            int n = Mathf.Max(1, P.NestLimit.Value);
            if (nox != null && Nox.Has(nox, StarDragonPlugin.Eye)) n++;     // Olho: +1
            if (nox != null && Nox.HeartLevel(nox) >= 5) n++;              // Coração do Ninho nível 5: +1
            return Mathf.Min(n, Weights.Length);
        }

        /// <summary>Tempo para chocar: Coração do Ninho nível 4 tira 10%.</summary>
        static float HatchTime(CharacterController nox)
        {
            float t = Mathf.Max(1f, P.NestHatchTime.Value);
            if (nox != null && Nox.HeartLevel(nox) >= 4) t *= 1f - Mathf.Clamp01(P.HeartHatch.Value);
            return t;
        }

        /// <summary>Tempo do ninho cheio: Coração do Ninho nível 1 soma 10%.</summary>
        static float StayTime(CharacterController nox)
        {
            float t = Mathf.Max(1f, P.NestDuration.Value);
            if (nox != null && Nox.HeartLevel(nox) >= 1) t *= 1f + Mathf.Max(0f, P.HeartStay.Value);
            return t;
        }

        /// <summary>Campos dos filhotes deste personagem: centro e peso dos abates (1, 0,5, 0,25).</summary>
        public static void PupFields(CharacterController cc, List<(Vector3 c, float w)> into)
        {
            if (cc == null || _nox == null || cc.Pointer != _nox.Pointer) return;
            foreach (var p in _pups) into.Add((p.Pos, Weights[Mathf.Clamp(p.Order, 0, Weights.Length - 1)]));
        }

        /// <summary>Chamado todo quadro durante a partida, depois de a Mechanics montar os campos.</summary>
        public static void Update(GameManager gm, float dt)
        {
            Fade(Time.deltaTime);
            if (!P.NestOn.Value) { if (_eggs.Count + _pups.Count > 0) Reset(); return; }
            var nox = FindNox(gm);
            if (nox == null) { if (_nox != null) Reset(); return; }
            _nox = nox;

            int limit = Limit(nox);
            float hatch = HatchTime(nox);
            if (_nestLeft >= 0f)
            {
                _nestLeft -= dt;
                // revezamento: na reta final do ninho cheio, ele já bota os ovos da próxima ninhada (um a cada 3 s),
                // que chocam assim que os filhotes atuais vão embora; a janela sem filhotes fica quase zero
                if (_nestLeft <= hatch && _eggs.Count < limit)
                {
                    _nextEgg -= dt;
                    if (_nextEgg <= 0f) { Lay(nox); _nextEgg = 3f; }
                }
                if (_nestLeft <= 0f) { WakeAll(); _nestLeft = -1f; _nextEgg = Mathf.Max(1f, P.NestEggInterval.Value); }
            }
            else if (_eggs.Count + _pups.Count < limit)
            {
                _nextEgg -= dt;
                if (_nextEgg <= 0f) { Lay(nox); _nextEgg = Mathf.Max(1f, P.NestEggInterval.Value); }
            }

            for (int i = _eggs.Count - 1; i >= 0; i--)
            {
                var e = _eggs[i];
                e.Left -= dt;
                if (e.Left > 0f) continue;
                if (_nestLeft >= 0f) { e.Left = 0f; continue; } // ovo da próxima ninhada espera os atuais irem embora
                if (_pups.Count >= limit) { e.Left = 0f; continue; }
                _eggs.RemoveAt(i);
                Hatch(e);
                if (_pups.Count >= limit && _nestLeft < 0f)
                {
                    _nestLeft = StayTime(nox);
                    _nextEgg = 0f; // a próxima ninhada começa assim que abrir a reta final
                    Mechanics.Log?.LogDebug($"Ninho cheio ({_pups.Count}): filhotes acordam em {_nestLeft:0} s.");
                }
            }

            MeasureMobSpeed(gm);
            Follow(nox, dt);
            KeepNear(nox);
            Animate(nox);
            Gems(nox, dt);
        }

        // ------------------------------------------------------------ voo atrás do Astrelion
        static float _mobSpeed = -1f, _mobClock;
        static readonly Dictionary<IntPtr, Vector3> _mobLast = new Dictionary<IntPtr, Vector3>();
        static readonly List<float> _mobSamples = new List<float>();

        /// <summary>Mede a velocidade real dos inimigos no mapa (mediana, fora dos campos, a cada 0,25 s).</summary>
        static void MeasureMobSpeed(GameManager gm)
        {
            float now = Time.time;
            float el = now - _mobClock;
            if (el < 0.25f) return;
            _mobClock = now;
            try
            {
                var list = gm?._stage?._spawnedEnemies;
                if (list == null) return;
                _mobSamples.Clear();
                Vector3 me = _nox != null ? _nox.transform.position : Vector3.zero;
                float skip = _nox != null ? PupRadius(_nox) * 1.3f : 0f;
                var seen = new Dictionary<IntPtr, Vector3>();
                int n = Mathf.Min(list.Count, 120);
                for (int i = 0; i < n; i++)
                {
                    var en = list[i];
                    if (en == null || en.WasCollected) continue;
                    Vector3 p = en.transform.position;
                    seen[en.Pointer] = p;
                    if (el > 1f || !_mobLast.TryGetValue(en.Pointer, out var q)) continue;
                    // fora dos campos (lá dentro a atração muda a velocidade)
                    if (Vector2.Distance(p, me) < skip) continue;
                    bool inPup = false;
                    foreach (var pp in _pups) if (Vector2.Distance(p, pp.Pos) < skip) { inPup = true; break; }
                    if (inPup) continue;
                    float v = Vector2.Distance(p, q) / el;
                    if (v > 0.05f && v < 15f) _mobSamples.Add(v); // ignora parados e teleportes
                }
                _mobLast.Clear();
                foreach (var kv in seen) _mobLast[kv.Key] = kv.Value;
                if (_mobSamples.Count >= 5)
                {
                    _mobSamples.Sort();
                    float med = _mobSamples[_mobSamples.Count / 2];
                    _mobSpeed = _mobSpeed < 0 ? med : Mathf.Lerp(_mobSpeed, med, 0.3f);
                }
            }
            catch { }
        }

        /// <summary>Os filhotes voam dormindo na direção do Astrelion, 10% mais rápido que os inimigos (padrão),
        /// e param na borda do campo dele, cada um do seu lado. As gemas e moedas guardadas vão junto.</summary>
        static void Follow(CharacterController nox, float dt)
        {
            if (_pups.Count == 0 || dt <= 0f) return;
            float mul = Mathf.Max(0f, P.NestPupSpeed.Value);
            if (mul <= 0f) return;
            float speed = (_mobSpeed > 0 ? _mobSpeed : 1f) * mul;
            Vector3 me = nox.transform.position;
            float stopAt = PupRadius(nox) * 1.2f;
            foreach (var p in _pups)
            {
                Vector2 off = p.Pos - me;
                float d = off.magnitude;
                if (d <= stopAt) continue;
                float step = Mathf.Min(speed * dt, d - stopAt);
                Vector3 to = p.Pos - (Vector3)(off / Mathf.Max(d, 1e-4f) * step);
                to.z = p.Pos.z;
                MoveParkedGems(p.Pos, to);
                p.Pos = to;
            }
        }

        /// <summary>Como os chefes: filhote que sai da tela reaparece na borda da tela, do lado em que estava,
        /// e as gemas guardadas com ele vão junto.</summary>
        static void KeepNear(CharacterController nox)
        {
            if (_pups.Count == 0) return;
            Camera cam = null;
            try { cam = Camera.main; } catch { }
            Vector3 me = nox.transform.position;
            foreach (var p in _pups)
            {
                Vector3 to;
                if (cam != null)
                {
                    var v = cam.WorldToViewportPoint(p.Pos);
                    if (v.x >= -0.02f && v.x <= 1.02f && v.y >= -0.02f && v.y <= 1.02f) continue; // ainda na tela
                    // da posição do Astrelion na tela até a direção do filhote, parando a 12% da borda
                    var c = cam.WorldToViewportPoint(me);
                    Vector2 dir = new Vector2(v.x - c.x, v.y - c.y);
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector2.right;
                    float k = float.MaxValue;
                    if (dir.x > 0) k = Mathf.Min(k, (0.88f - c.x) / dir.x); else if (dir.x < 0) k = Mathf.Min(k, (0.12f - c.x) / dir.x);
                    if (dir.y > 0) k = Mathf.Min(k, (0.88f - c.y) / dir.y); else if (dir.y < 0) k = Mathf.Min(k, (0.12f - c.y) / dir.y);
                    if (k == float.MaxValue || k < 0) k = 0.3f;
                    var vp = new Vector3(c.x + dir.x * k, c.y + dir.y * k, v.z);
                    to = cam.ViewportToWorldPoint(vp);
                    to.z = p.Pos.z;
                }
                else
                {
                    float d = Vector2.Distance(me, p.Pos);
                    if (d <= 8f) continue;
                    to = me + (p.Pos - me).normalized * 5f; to.z = p.Pos.z;
                }
                MoveParkedGems(p.Pos, to);
                p.Pos = to;
            }
        }

        static void MoveParkedGems(Vector3 from, Vector3 to)
        {
            Vector2 delta = to - from;
            foreach (var g in _gems)
            {
                try
                {
                    if (g == null || g.WasCollected || !g.gameObject.activeInHierarchy) continue;
                    Vector3 gp = g.transform.position;
                    if (Vector2.Distance(gp, from) <= GemPark + 0.1f) MoveGem(g, gp, delta);
                }
                catch { }
            }
        }

        static CharacterController FindNox(GameManager gm)
        {
            var cs = gm?._characters;
            if (cs == null) return null;
            for (int i = 0; i < cs.Count; i++)
            {
                var cc = cs[i];
                if (cc != null && !cc.WasCollected && Nox.Is(cc)) return cc;
            }
            return null;
        }

        static void Lay(CharacterController nox)
        {
            var t = new Thing { Pos = nox.transform.position, Left = HatchTime(nox), Phase = UnityEngine.Random.value * 6.28f };
            t.Go = Visual("StarDragonEgg", _eggSprite, nox, out t.Sr);
            _eggs.Add(t);
            Sfx.Play(Sfx.Kind.Egg);
            Mechanics.Log?.LogDebug($"Ninho: ovo em {t.Pos.x:0.0},{t.Pos.y:0.0} (choca em {t.Left:0} s).");
        }

        static void Hatch(Thing e)
        {
            e.Order = _pups.Count;
            if (e.Sr != null && !e.Sr.WasCollected && _pupSprite != null) e.Sr.sprite = _pupSprite;
            // anel discreto mostrando o campo do filhote
            var ring = Art.Ring;
            if (ring != null && _nox != null)
            {
                e.RingGo = new GameObject("StarDragonPupRing");
                Object.DontDestroyOnLoad(e.RingGo);
                e.RingR = e.RingGo.AddComponent<SpriteRenderer>();
                e.RingR.sprite = ring;
                CopyLook(_nox, e.RingR, -2);
            }
            _pups.Add(e);
            Sfx.Play(Sfx.Kind.Hatch);
            Mechanics.Log?.LogDebug($"Ninho: filhote {e.Order + 1} chocou.");
        }

        static void WakeAll()
        {
            foreach (var p in _pups) _fading.Add(p);
            if (_pups.Count > 0) Sfx.Play(Sfx.Kind.Leave);
            _pups.Clear();
            _fadeT = 0f;
            Mechanics.Log?.LogDebug("Ninho: os filhotes acordaram e foram embora.");
        }

        // ------------------------------------------------------------ desenho
        static GameObject Visual(string name, Sprite sp, CharacterController nox, out SpriteRenderer sr)
        {
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            CopyLook(nox, sr, -1);
            return go;
        }

        static void CopyLook(CharacterController nox, SpriteRenderer sr, int orderOffset)
        {
            try
            {
                var pr = nox.GetComponentInChildren<SpriteRenderer>();
                if (pr == null) return;
                sr.sortingLayerID = pr.sortingLayerID;
                sr.sortingOrder = pr.sortingOrder + orderOffset;
                if (pr.sharedMaterial != null) sr.sharedMaterial = pr.sharedMaterial;
            }
            catch { }
        }

        /// <summary>Altura do personagem no mundo: os ovos e filhotes são desenhados proporcionais a ele.</summary>
        static float NoxHeight(CharacterController nox)
        {
            try { var pr = nox.GetComponentInChildren<SpriteRenderer>(); if (pr != null) return Mathf.Max(0.1f, pr.bounds.size.y); } catch { }
            return 0.34f;
        }

        /// <summary>Raio do campo dos filhotes: o do Dente do Nox (sem o Dente, o tamanho do nível 1).</summary>
        static float PupRadius(CharacterController nox)
        {
            float r = Mechanics.FieldRadius(nox);
            return r > 0.05f ? r : 1.2f;
        }

        static void Animate(CharacterController nox)
        {
            float h = NoxHeight(nox);
            float r = PupRadius(nox);
            float t = Time.time;
            foreach (var e in _eggs) Place(e, h * 0.75f, t);
            foreach (var p in _pups)
            {
                Place(p, h * 0.95f, t);
                if (p.RingGo != null && !p.RingGo.WasCollected && p.RingR != null && p.RingR.sprite != null && r > 0)
                {
                    float spriteW = p.RingR.sprite.rect.width / p.RingR.sprite.pixelsPerUnit;
                    float s = 2f * r / Mathf.Max(0.01f, spriteW);
                    p.RingGo.transform.position = p.Pos;
                    p.RingGo.transform.localScale = new Vector3(s, s, 1f);
                    p.RingGo.transform.rotation = Quaternion.Euler(0, 0, (t * 18f) % 360f);
                    float a = 0.22f + 0.08f * Mathf.Sin(t * 2f + p.Phase);
                    p.RingR.color = new Color(0.6f, 0.8f, 1f, a);
                }
            }
        }

        /// <summary>Flutua como os itens no chão do jogo: sobe e desce devagar.</summary>
        static void Place(Thing x, float height, float t)
        {
            if (x.Go == null || x.Go.WasCollected || x.Sr == null || x.Sr.sprite == null) return;
            float spriteH = x.Sr.sprite.rect.height / x.Sr.sprite.pixelsPerUnit;
            float s = height / Mathf.Max(0.01f, spriteH);
            float bob = Mathf.Sin(t * (2f * Mathf.PI / 1.6f) + x.Phase) * height * 0.08f;
            x.Go.transform.position = new Vector3(x.Pos.x, x.Pos.y + bob, x.Pos.z);
            x.Go.transform.localScale = new Vector3(s, s, 1f);
        }

        static void Fade(float dt)
        {
            if (_fading.Count == 0) return;
            _fadeT += dt;
            float k = Mathf.Clamp01(_fadeT / 0.6f);
            foreach (var f in _fading)
            {
                if (f.Go != null && !f.Go.WasCollected)
                {
                    f.Go.transform.position += new Vector3(0, dt * 0.6f, 0);
                    if (f.Sr != null) f.Sr.color = new Color(1, 1, 1, 1f - k);
                }
                if (f.RingR != null && !f.RingR.WasCollected) f.RingR.color = new Color(0.6f, 0.8f, 1f, 0.25f * (1f - k));
            }
            if (k >= 1f) { foreach (var f in _fading) Destroy(f); _fading.Clear(); }
        }

        static void Destroy(Thing t)
        {
            try { if (t.Go != null && !t.Go.WasCollected) Object.Destroy(t.Go); } catch { }
            try { if (t.RingGo != null && !t.RingGo.WasCollected) Object.Destroy(t.RingGo); } catch { }
        }

        // ------------------------------------------------------------ gemas de experiência
        /// <summary>Gemas e moedas num raio de 6× o Magnetismo do personagem voam para o filhote mais perto e,
        /// quando chegam nele, seguem direto para o Astrelion.</summary>
        static void Gems(CharacterController nox, float dt)
        {
            if (_gemFailed || _pups.Count == 0 || dt <= 0f) return;
            try
            {
                if (Time.unscaledTime >= _nextGemScan)
                {
                    _nextGemScan = Time.unscaledTime + GemScan;
                    _gems.Clear();
                    // lista geral de itens no chão do jogo, filtrada por tipo (gemas de experiência e moedas)
                    var list = PickupManager.Pickups;
                    int total = list?.Count ?? 0;
                    for (int i = 0; i < total; i++)
                    {
                        var g = list[i];
                        if (g == null || g.WasCollected) continue;
                        ItemType ty;
                        try { ty = g.PickupType; } catch { continue; }
                        if (ty == ItemType.GEM || ty == ItemType.COIN || ty == ItemType.COINBAG1 || ty == ItemType.COINBAG2 || ty == ItemType.COINBAGMAX) _gems.Add(g);
                    }
                    _diagTotal = total;
                }
                float magnet = MagnetRadius(nox);
                float field = PupRadius(nox);
                float reach = Mathf.Max(6f * magnet, 2f * field); // 6x o ímã, e nunca menos que 2x o campo
                Vector3 me = nox.transform.position;

                int inReach = 0, moved = 0;
                foreach (var g in _gems)
                {
                    if (g == null || g.WasCollected || !g.gameObject.activeInHierarchy) continue;
                    bool going = false;
                    try { going = g._goToPlayer; } catch { }
                    if (going) continue;
                    Vector3 gp = g.transform.position;
                    int best = -1; float bd = float.MaxValue;
                    for (int k = 0; k < _pups.Count; k++)
                    {
                        float d = Vector2.Distance(gp, _pups[k].Pos);
                        if (d <= reach && d < bd) { bd = d; best = k; }
                    }
                    if (best < 0) continue;
                    inReach++;
                    if (bd <= GemPark + 0.05f)
                    {
                        // chegou no filhote: segue direto para o Astrelion (o filhote não guarda nada)
                        try { g.GoToThePlayer(); } catch { }
                        continue;
                    }
                    float step = Mathf.Min(GemSpeed * dt, bd - GemPark);
                    var dir = ((Vector2)(_pups[best].Pos - gp)).normalized * step;
                    MoveGem(g, gp, dir);
                    moved++;
                }
                // diagnóstico curto no log (3 vezes por partida), para saber se as gemas estão sendo achadas
                if (_diagCount < 3 && Time.unscaledTime >= _diagNext)
                {
                    _diagCount++; _diagNext = Time.unscaledTime + 20f;
                    Mechanics.Log?.LogInfo($"Ninho: {_diagTotal} itens no chão, {_gems.Count} gemas/moedas, {inReach} no alcance dos filhotes, {moved} indo para eles (alcance {reach:0.0}, ímã {magnet:0.00}, campo {field:0.0}).");
                }
            }
            catch (Exception e) { _gemFailed = true; Mechanics.Log?.LogWarning("Ninho: gemas desligadas: " + e.Message); }
        }

        static void MoveGem(Pickup g, Vector3 gp, Vector2 dir)
        {
            g.transform.position = new Vector3(gp.x + dir.x, gp.y + dir.y, gp.z);
            try
            {
                var body = g.body;
                if (body != null) { var bp = body._position; body._position = new Unity.Mathematics.float2(bp.x + dir.x, bp.y + dir.y); }
            }
            catch { }
        }

        static float MagnetRadius(CharacterController nox)
        {
            try
            {
                var m = nox.Magnet;
                if (m != null)
                {
                    // tamanho real do ímã no mundo: o desenho dele (mesmo escondido) na escala atual
                    var r = m._renderer;
                    if (r != null && r.sprite != null)
                    {
                        float e = r.sprite.bounds.extents.x * Mathf.Abs(r.transform.lossyScale.x);
                        if (e > 0.01f) return Mathf.Clamp(e, 0.1f, 8f);
                    }
                    float v = m.Radius.GetValue();
                    if (v > 5f) v /= 100f; // valor em pixels
                    if (v > 0.01f) return Mathf.Clamp(v, 0.1f, 8f);
                }
            }
            catch { }
            return 0.4f;
        }

        // ------------------------------------------------------------ indicador na tela
        /// <summary>Texto do indicador: filhotes ativos/limite e quanto falta para o próximo ovo,
        /// para o ovo chocar ou para os filhotes acordarem. Null quando não há ninho.</summary>
        public static string HudText(out bool sleeping)
        {
            sleeping = false;
            if (_nox == null || !P.NestOn.Value) return null;
            int limit = Limit(_nox);
            float left;
            if (_nestLeft >= 0f) { left = _nestLeft; sleeping = true; }
            else if (_eggs.Count + _pups.Count < limit) left = _nextEgg;
            else
            {
                left = float.MaxValue;
                foreach (var e in _eggs) left = Mathf.Min(left, e.Left);
                if (left == float.MaxValue) left = 0;
            }
            // alterna a cada 3 s: filhotes ativos, o próximo tempo (ovo ou partida) e os ovos chocando
            bool pt = Mechanics.Pt();
            int view = Mathf.FloorToInt(Time.time / 3f) % 3;
            int eggs = _eggs.Count;
            if (view == 2 && eggs == 0) view = 1;
            switch (view)
            {
                case 0:
                    return pt ? $"Filhotes {_pups.Count}/{limit}" : $"Hatchlings {_pups.Count}/{limit}";
                case 1:
                {
                    int s = Mathf.Max(0, Mathf.CeilToInt(left));
                    string clock = $"{s / 60}:{s % 60:00}";
                    if (_nestLeft >= 0f) return pt ? $"Partem em {clock}" : $"Leave in {clock}";
                    return pt ? $"Próximo ovo {clock}" : $"Next egg {clock}";
                }
                default:
                {
                    float hl = float.MaxValue;
                    foreach (var e in _eggs) hl = Mathf.Min(hl, e.Left);
                    int s = Mathf.Max(0, Mathf.CeilToInt(hl == float.MaxValue ? 0 : hl));
                    string clock = $"{s / 60}:{s % 60:00}";
                    return pt ? $"Chocando {eggs}  {clock}" : $"Hatching {eggs}  {clock}";
                }
            }
        }
    }
}
