using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using VampireSurvivors.Data;
using VampireSurvivors.Data.Characters;
using VampireSurvivors.UI;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects.Characters;
using VampireSurvivors.Objects.Weapons;

namespace StarDragon
{
    /// <summary>
    /// Astrelion Nox: personagem pelo sistema oficial de personagens personalizados do jogo (1.17+).
    /// O mod instala a pasta dele em CustomCharacters e cuida das passivas:
    /// começa com o Dente, acúmulos mais rápidos, Rerrolagem pela execução e o puxão do Pentagrama.
    /// </summary>
    internal static class Nox
    {
        public const string CharName = "Astrelion";
        const string Folder = "AstrelionNox";

        static StarDragonPlugin P => StarDragonPlugin.Instance;
        static readonly Dictionary<IntPtr, bool> _isNox = new Dictionary<IntPtr, bool>();
        static readonly Dictionary<IntPtr, int> _rerollsGiven = new Dictionary<IntPtr, int>();
        static readonly HashSet<IntPtr> _fangChecked = new HashSet<IntPtr>();
        static readonly HashSet<IntPtr> _breathGiven = new HashSet<IntPtr>();
        static readonly HashSet<CharacterType> _noxTypes = new HashSet<CharacterType>();
        static float _runStart, _nextData;
        static bool _loggedData, _levelGiven;

        // ------------------------------------------------------------ instalação
        /// <summary>Copia a pasta do personagem para ...\LocalLow\poncle\Vampire Survivors\CustomCharacters (só o que mudou).</summary>
        public static void Install(string pluginDir)
        {
            try
            {
                if (!P.NoxInstall.Value) { Mechanics.Log?.LogDebug("Astrelion Nox: instalação desligada no arquivo de configuração."); return; }
                string src = Path.Combine(pluginDir, Folder);
                if (!Directory.Exists(src)) { Mechanics.Log?.LogWarning("Astrelion Nox: pasta do personagem não encontrada em " + src); return; }
                string dst = Path.Combine(Application.persistentDataPath, "CustomCharacters", Folder);
                int copied = 0;
                foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(src.Length).TrimStart('\\', '/');
                    string to = Path.Combine(dst, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (File.Exists(to) && Same(f, to)) continue;
                    File.Copy(f, to, true);
                    copied++;
                }
                Mechanics.Log?.LogInfo($"Astrelion Nox: personagem em {dst} ({copied} arquivo(s) atualizado(s)).");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: instalação falhou: " + e.Message); }
        }

        static bool Same(string a, string b)
        {
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        // ------------------------------------------------------------ gancho do Pentagrama
        public static void Hook(Harmony h)
        {
            // Pentagrama comum: só puxa o mapa se o Dente já virou Olho. Lua Deslumbrante (Pentagrama evoluído): sempre.
            TryPatch(h, typeof(PentagramWeapon), "FirePentagram", nameof(AfterPentagram), false);
            TryPatch(h, typeof(SireWeapon), "FireSire", nameof(AfterGorgeousMoon), false);

            // tela de seleção: descobre qual quadro é o do Nox e põe o ícone do Dente no quadro e no painel
            // (sem gancho no SetData do quadro: o parâmetro Nullable dele quebra a ponte do Il2CppInterop e a tela inteira)
            TryPatch(h, typeof(CharacterItemUI), "SetWeaponIconSprite", nameof(AfterItemIcon), false);
            try
            {
                foreach (var m in typeof(CharacterSelectInfoPanel).GetMethods())
                    if (m.Name == "SetWeaponIconSprite") h.Patch(m, postfix: new HarmonyMethod(typeof(Nox), nameof(AfterPanelIcon)));
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: gancho do painel falhou: " + e.Message); }
        }

        static void TryPatch(Harmony h, Type t, string name, string hook, bool prefix)
        {
            try
            {
                var m = AccessTools.Method(t, name);
                if (m == null) { Mechanics.Log?.LogWarning($"Astrelion Nox: {t.Name}.{name} não encontrado."); return; }
                var hm = new HarmonyMethod(typeof(Nox), hook);
                if (prefix) h.Patch(m, prefix: hm); else h.Patch(m, postfix: hm);
            }
            catch (Exception e) { Mechanics.Log?.LogWarning($"Astrelion Nox: gancho {name} falhou: " + e.Message); }
        }

        static void AfterItemIcon(CharacterItemUI __instance)
        {
            try
            {
                if (__instance == null) return;
                var t = __instance.Type;
                // tipo ainda desconhecido: relê os personagens do jogo (no máximo 2x por segundo)
                if (!_noxTypes.Contains(t) && Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.5f; PatchData(Injector.Data, true); }
                if (_noxTypes.Contains(t)) ShowFang(__instance._WeaponIcon);
            }
            catch { }
        }
        static float _nextScan;

        static void AfterPanelIcon(CharacterSelectInfoPanel __instance, CharacterData __1)
        {
            try { if (__instance != null && IsNoxData(__1)) ShowFang(__instance._weaponIcon); } catch { }
        }

        static void ShowFang(Image img)
        {
            if (img == null || Injector.FangSprite == null) return;
            img.sprite = Injector.FangSprite;
            img.color = Color.white;
            img.preserveAspect = true;
            img.enabled = true;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
        }

        static bool IsNoxData(CharacterData d) => d != null && (d.charName ?? "").Trim().Equals(CharName, StringComparison.OrdinalIgnoreCase);

        static void AfterPentagram(PentagramWeapon __instance)
        {
            try
            {
                var cc = __instance?.Owner;
                if (cc == null || !P.NoxPullOn.Value || !Is(cc) || !Has(cc, StarDragonPlugin.Eye)) return;
                Mechanics.StartNoxPull(Mathf.Max(0.1f, P.NoxPullDuration.Value));
            }
            catch { }
        }

        static void AfterGorgeousMoon(SireWeapon __instance)
        {
            try
            {
                var cc = __instance?.Owner;
                if (cc == null || !P.NoxPullOn.Value || !Is(cc)) return;
                Mechanics.StartNoxPull(Mathf.Max(0.1f, P.NoxPullDuration.Value));
            }
            catch { }
        }

        // ------------------------------------------------------------ quem é o Nox
        public static bool Is(CharacterController cc)
        {
            if (cc == null) return false;
            if (_isNox.TryGetValue(cc.Pointer, out bool v)) return v;
            v = false;
            try
            {
                var d = cc.CurrentCharacterData;
                v = d != null && (d.charName ?? "").Trim().Equals(CharName, StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            _isNox[cc.Pointer] = v;
            if (v) Mechanics.Log?.LogDebug("Astrelion Nox em jogo.");
            return v;
        }

        public static float StackMul(CharacterController cc) => Is(cc) ? 1f + Mathf.Max(0f, P.NoxStackBonus.Value) : 1f;

        // ------------------------------------------------------------ começa com o Dente
        /// <summary>Descobre qual tipo de personagem o jogo deu ao Nox (para pôr o ícone do Dente na seleção).</summary>
        public static void PatchData(DataManager dm, bool force = false)
        {
            if (dm == null) return;
            float now = Time.unscaledTime;
            if (!force && now < _nextData) return;
            _nextData = now + 2f;
            try
            {
                var all = dm._characterData;
                if (all == null) return;
                foreach (var kv in all)
                {
                    var list = kv.Value;
                    if (list == null || list.Count == 0 || list[0] == null) continue;
                    var d = list[0];
                    if (!IsNoxData(d)) continue;
                    // só anota quem é o Nox; os dados ficam como o jogo carregou (arma inicial VOID) e o mod
                    // entrega o Dente no começo da partida, sem arriscar a tela de seleção com uma arma que o jogo não conhece
                    if (_noxTypes.Add(kv.Key)) Mechanics.Log?.LogDebug($"Astrelion Nox: personagem {kv.Key} na seleção.");
                }
            }
            catch (Exception e) { if (!_loggedData) { _loggedData = true; Mechanics.Log?.LogWarning("Astrelion Nox: dados: " + e.Message); } }
        }

        public static void ResetRun()
        {
            _isNox.Clear(); _rerollsGiven.Clear(); _fangChecked.Clear(); _breathGiven.Clear(); _levelGiven = false; Breath.Reset();
            _runStart = Time.unscaledTime;
        }

        /// <summary>Em partida: garante o Dente (se os dados não pegaram) e dá a Rerrolagem pela execução.</summary>
        public static void Update(GameManager gm)
        {
            var cs = gm?._characters;
            if (cs == null) return;
            for (int i = 0; i < cs.Count; i++)
            {
                var cc = cs[i];
                if (cc == null || cc.WasCollected || !Is(cc)) continue;
                EnsureFang(gm, cc);
                GiveBreath(gm, cc);
                GiveFirstLevel(gm, cc);
                GiveRerolls(cc);
            }
        }

        static void EnsureFang(GameManager gm, CharacterController cc)
        {
            if (!P.NoxFangStart.Value || _fangChecked.Contains(cc.Pointer)) return;
            if (Time.unscaledTime - _runStart < 1.5f) return; // deixa o jogo dar a arma inicial primeiro
            _fangChecked.Add(cc.Pointer);
            try
            {
                if (Has(cc, StarDragonPlugin.Fang) || Has(cc, StarDragonPlugin.Eye)) return;
                gm._weaponsFacade.AddWeapon(StarDragonPlugin.Fang, cc, true);
                Mechanics.Log?.LogDebug("Astrelion Nox: Dente adicionado no começo da partida.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: não consegui dar o Dente: " + e.Message); }
        }

        /// <summary>Sopro Estelar: bola de fogo escondida (não ocupa espaço de arma). Vale com ou sem o Dente.</summary>
        static void GiveBreath(GameManager gm, CharacterController cc)
        {
            if (!P.BreathOn.Value || _breathGiven.Contains(cc.Pointer)) return;
            if (Time.unscaledTime - _runStart < 1.5f) return;
            _breathGiven.Add(cc.Pointer);
            try
            {
                gm._weaponsFacade.AddHiddenWeapon(StarDragonPlugin.Breath, cc, false, false);
                Mechanics.Log?.LogDebug("Astrelion Nox: Sopro Estelar (bola de fogo escondida) ativo.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: Sopro Estelar: " + e.Message); }
        }

        /// <summary>Começa ganhando 1 nível: o Dente sozinho não mata, então o primeiro level-up vem de graça
        /// para escolher uma arma de dano. Uma vez por partida (a experiência é do grupo).</summary>
        static void GiveFirstLevel(GameManager gm, CharacterController cc)
        {
            if (_levelGiven || !P.NoxFirstLevel.Value) return;
            if (Time.unscaledTime - _runStart < 2f) return; // depois do Dente e da tela de início
            _levelGiven = true;
            try
            {
                if (cc.Level > 1) return;
                float need = gm.LevelUpFactory.XpRequiredToLevelUp - cc.Xp + 0.01f;
                if (need <= 0) return;
                gm.AddPlayerXp(need, XPMultiplierMode.IgnoreAll);
                Mechanics.Log?.LogDebug("Astrelion Nox: 1 nível de graça no começo da partida.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: nível inicial: " + e.Message); }
        }

        /// <summary>Rerrolagens que a execução já deu a este personagem (para o painel).</summary>
        internal static int RerollsGiven(CharacterController cc)
        {
            if (cc == null) return 0;
            _rerollsGiven.TryGetValue(cc.Pointer, out int g);
            return g;
        }

        /// <summary>Nível do Coração do Ninho do personagem (0 = não tem).</summary>
        internal static int HeartLevel(CharacterController cc)
        {
            try
            {
                var acc = cc?._accessoriesManager?.ActiveEquipment;
                if (acc == null) return 0;
                for (int i = 0; i < acc.Count; i++) { var e = acc[i]; if (e != null && e.Type == StarDragonPlugin.Heart) return Math.Max(1, e.Level); }
            }
            catch { }
            return 0;
        }

        internal static bool Has(CharacterController cc, WeaponType t)
        {
            var eq = cc._weaponsManager?.ActiveEquipment;
            if (eq == null) return false;
            for (int i = 0; i < eq.Count; i++) { var w = eq[i]; if (w != null && w.Type == t) return true; }
            return false;
        }

        static void GiveRerolls(CharacterController cc)
        {
            int step = Mathf.Max(1, Mathf.RoundToInt(P.NoxRerollStep.Value));
            int target = Mathf.Clamp(Mathf.FloorToInt(Mechanics.Rate(cc.Pointer) * 100f / step + 1e-4f), 0, Mathf.Max(0, P.NoxRerollMax.Value));
            _rerollsGiven.TryGetValue(cc.Pointer, out int given);
            if (target <= given) return; // Rerrolagem já dada não volta (é gasta no level-up)
            try
            {
                var r = cc.PlayerStats.ReRolls;
                r.Val = r.Val + (target - given);
                _rerollsGiven[cc.Pointer] = target;
                Mechanics.Log?.LogDebug($"Astrelion Nox: +{target - given} Rerrolagem (execução {Mechanics.RateText(Mechanics.Rate(cc.Pointer))}, {target}/{P.NoxRerollMax.Value}).");
            }
            catch (Exception e) { _rerollsGiven[cc.Pointer] = target; Mechanics.Log?.LogWarning("Astrelion Nox: Rerrolagem: " + e.Message); }
        }
    }
}
