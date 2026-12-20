using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using VampireSurvivors.Data;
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
        static float _runStart, _nextData;
        static bool _loggedData, _levelGiven;

        // ------------------------------------------------------------ instalação
        /// <summary>Copia a pasta do personagem para ...\LocalLow\poncle\Vampire Survivors\CustomCharacters (só o que mudou).</summary>
        public static void Install(string pluginDir)
        {
            try
            {
                if (!P.NoxInstall.Value) { Mechanics.Log?.LogInfo("Astrelion Nox: instalação desligada no arquivo de configuração."); return; }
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
            try
            {
                var m = AccessTools.Method(typeof(PentagramWeapon), "FirePentagram");
                if (m == null) { Mechanics.Log?.LogWarning("Astrelion Nox: PentagramWeapon.FirePentagram não encontrado."); return; }
                h.Patch(m, postfix: new HarmonyMethod(typeof(Nox), nameof(AfterPentagram)));
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: gancho do Pentagrama falhou: " + e.Message); }
        }

        static void AfterPentagram(PentagramWeapon __instance)
        {
            try
            {
                var cc = __instance?.Owner;
                if (cc == null || !Is(cc)) return;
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
            if (v) Mechanics.Log?.LogInfo("Astrelion Nox em jogo.");
            return v;
        }

        public static float StackMul(CharacterController cc) => Is(cc) ? 1f + Mathf.Max(0f, P.NoxStackBonus.Value) : 1f;

        // ------------------------------------------------------------ começa com o Dente
        /// <summary>Fora das partidas: põe o Dente como arma inicial nos dados do personagem (aparece na seleção).</summary>
        public static void PatchData(DataManager dm)
        {
            if (dm == null || !P.NoxFangStart.Value) return;
            float now = Time.unscaledTime;
            if (now < _nextData) return;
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
                    if (!(d.charName ?? "").Trim().Equals(CharName, StringComparison.OrdinalIgnoreCase)) continue;
                    var sw = d.startingWeapon;
                    if (sw != null && sw.HasValue && sw.Value == StarDragonPlugin.Fang) continue;
                    d.startingWeapon = new Il2CppSystem.Nullable<WeaponType>(StarDragonPlugin.Fang);
                    if (!_loggedData) { _loggedData = true; Mechanics.Log?.LogInfo($"Astrelion Nox: Dente como arma inicial (personagem {kv.Key})."); }
                }
            }
            catch (Exception e) { if (!_loggedData) { _loggedData = true; Mechanics.Log?.LogWarning("Astrelion Nox: dados: " + e.Message); } }
        }

        public static void ResetRun()
        {
            _isNox.Clear(); _rerollsGiven.Clear(); _fangChecked.Clear(); _levelGiven = false;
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
                Mechanics.Log?.LogInfo("Astrelion Nox: Dente adicionado no começo da partida.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: não consegui dar o Dente: " + e.Message); }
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
                Mechanics.Log?.LogInfo("Astrelion Nox: 1 nível de graça no começo da partida.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Astrelion Nox: nível inicial: " + e.Message); }
        }

        static bool Has(CharacterController cc, WeaponType t)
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
                Mechanics.Log?.LogInfo($"Astrelion Nox: +{target - given} Rerrolagem (execução {Mechanics.RateText(Mechanics.Rate(cc.Pointer))}, {target}/{P.NoxRerollMax.Value}).");
            }
            catch (Exception e) { _rerollsGiven[cc.Pointer] = target; Mechanics.Log?.LogWarning("Astrelion Nox: Rerrolagem: " + e.Message); }
        }
    }
}
