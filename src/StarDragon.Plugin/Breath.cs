using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Interfaces;
using VampireSurvivors.Objects;
using VampireSurvivors.Objects.Characters;
using VampireSurvivors.Objects.Projectiles;

namespace StarDragon
{
    /// <summary>
    /// Sopro Estelar: bola de fogo escondida do Astrelion Nox (Varinha de Fogo com 1 só bola).
    /// Desenho recolorido em azul cósmico; o dano da bola é multiplicado por (1 + execução × 5).
    /// Funciona mesmo sem o Dente (aí o extra é zero e fica só o dano da bola).
    /// </summary>
    internal static class Breath
    {
        static StarDragonPlugin P => StarDragonPlugin.Instance;
        sealed class Tracked { public FireballProjectile Proj; public SpriteRenderer Sr; public Sprite Original; }
        static readonly Dictionary<IntPtr, Tracked> _live = new Dictionary<IntPtr, Tracked>();
        static readonly Dictionary<IntPtr, Sprite> _recolored = new Dictionary<IntPtr, Sprite>();
        static readonly HashSet<IntPtr> _recolorFailed = new HashSet<IntPtr>();
        static bool _loggedHit;

        public static void Hook(Harmony h)
        {
            Patch(h, "InitProjectile", nameof(AfterInit));
            Patch(h, "OnHasHitAnObject", nameof(AfterHit));
        }

        static void Patch(Harmony h, string name, string hook)
        {
            try
            {
                var m = AccessTools.Method(typeof(FireballProjectile), name);
                if (m == null) { Mechanics.Log?.LogWarning("Sopro Estelar: FireballProjectile." + name + " não encontrado."); return; }
                h.Patch(m, postfix: new HarmonyMethod(typeof(Breath), hook));
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Sopro Estelar: gancho " + name + " falhou: " + e.Message); }
        }

        static bool IsBreath(Projectile p)
        {
            try { var w = p?.Weapon; return w != null && w.Type == StarDragonPlugin.Breath; } catch { return false; }
        }

        // ------------------------------------------------------------ cor
        static void AfterInit(FireballProjectile __instance)
        {
            try
            {
                if (__instance == null) return;
                var key = __instance.Pointer;
                if (!IsBreath(__instance))
                {
                    // o mesmo objeto pode voltar como bola de fogo comum: devolve o desenho original
                    if (_live.TryGetValue(key, out var old)) { if (old.Sr != null && old.Original != null) old.Sr.sprite = old.Original; _live.Remove(key); }
                    return;
                }
                var sr = __instance.GetComponentInChildren<SpriteRenderer>(true);
                if (sr == null) return;
                if (!_live.ContainsKey(key)) _live[key] = new Tracked { Proj = __instance, Sr = sr, Original = sr.sprite };
                Apply(_live[key]);
            }
            catch { }
        }

        /// <summary>Chamado todo quadro: a animação da bola troca o desenho, então troca de novo pelo azul.</summary>
        public static void Update()
        {
            if (_live.Count == 0) return;
            List<IntPtr> dead = null;
            foreach (var kv in _live)
            {
                var t = kv.Value;
                bool alive = false;
                try { alive = t.Proj != null && !t.Proj.WasCollected && t.Proj.gameObject.activeInHierarchy && t.Sr != null && !t.Sr.WasCollected; } catch { }
                if (!alive) { (dead ??= new List<IntPtr>()).Add(kv.Key); continue; }
                Apply(t);
            }
            if (dead != null) foreach (var k in dead) _live.Remove(k);
        }

        public static void Reset() { _live.Clear(); }

        static void Apply(Tracked t)
        {
            var cur = t.Sr.sprite;
            if (cur == null) return;
            foreach (var s in _recolored.Values) if (s != null && s.Pointer == cur.Pointer) return; // já é azul
            if (t.Original == null || !_recolored.ContainsKey(t.Original.Pointer)) t.Original = cur;
            var blue = Recolor(cur);
            if (blue != null) t.Sr.sprite = blue;
            else t.Sr.color = new Color(0.55f, 0.75f, 1f, 1f); // sem acesso ao desenho: só tinge
        }

        /// <summary>Copia o desenho da bola (do atlas do jogo) e gira a cor: laranja → azul cósmico.</summary>
        static Sprite Recolor(Sprite src)
        {
            var key = src.Pointer;
            if (_recolored.TryGetValue(key, out var done)) return done;
            if (_recolorFailed.Contains(key)) return null;
            RenderTexture rt = null; var prev = RenderTexture.active;
            try
            {
                var tex = src.texture;
                var r = src.textureRect;
                int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
                if (tex == null || w <= 0 || h <= 0 || w > 512 || h > 512) throw new Exception("tamanho");
                rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
                read.Apply();
                var px = read.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    if (c.a == 0) continue;
                    Color.RGBToHSV(new Color32(c.r, c.g, c.b, 255), out float hh, out float ss, out float vv);
                    // laranja/amarelo (0-60°) vira azul/ciano (190-250°); o centro claro fica quase branco-azulado
                    hh = Mathf.Repeat(hh + P.BreathHueShift.Value / 360f, 1f);
                    var o = Color.HSVToRGB(hh, ss, vv);
                    px[i] = new Color32((byte)(o.r * 255), (byte)(o.g * 255), (byte)(o.b * 255), c.a);
                }
                var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                outTex.SetPixels32(px);
                outTex.Apply();
                UnityEngine.Object.Destroy(read);
                var pivot = new Vector2(src.pivot.x / src.rect.width, src.pivot.y / src.rect.height);
                var sp = Sprite.Create(outTex, new Rect(0, 0, w, h), pivot, src.pixelsPerUnit);
                sp.name = "sopro_estelar_" + src.name;
                outTex.hideFlags = HideFlags.DontUnloadUnusedAsset; sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _recolored[key] = sp;
                return sp;
            }
            catch (Exception e)
            {
                _recolorFailed.Add(key);
                Mechanics.Log?.LogWarning("Sopro Estelar: não consegui recolorir (" + e.Message + "), uso só um tom azul.");
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        // ------------------------------------------------------------ dano extra
        static void AfterHit(FireballProjectile __instance, IDamageable __0)
        {
            try
            {
                if (__0 == null || !IsBreath(__instance)) return;
                float mul = Mathf.Max(0f, P.BreathBonus.Value);
                if (mul <= 0) return;
                var en = __0.TryCast<EnemyController>();
                var owner = __instance.Weapon?.Owner;
                if (en == null || owner == null) return;
                float rate = Mechanics.Rate(owner.Pointer);
                if (rate <= 0) return;
                float hp = en.Hp;
                if (hp <= 0) return;
                // multiplica a própria bola: dano total = dano da bola × (1 + execução × 5)
                float hit = Mathf.Max(0f, __instance.Weapon.PPower()) * 10f;
                float bonus = hit * rate * P.BreathScale.Value * mul;
                if (bonus <= 0) return;
                en.GetDamaged(bonus, HitVfxType.Blue, 0f, StarDragonPlugin.Breath, false);
                try { __instance.Weapon.AddStatsInflictedDamage(Mathf.Min(bonus, hp)); } catch { }
                if (!_loggedHit) { _loggedHit = true; Mechanics.Log?.LogDebug($"Sopro Estelar: +{bonus:0.##} de dano extra (bola {hit:0.#}, execução {Mechanics.RateText(rate)})."); }
            }
            catch { }
        }
    }
}
