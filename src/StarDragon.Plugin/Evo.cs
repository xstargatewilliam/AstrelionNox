using System;
using HarmonyLib;
using VampireSurvivors.Data;
using VampireSurvivors.Data.Weapons;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects;
using VampireSurvivors.Objects.Characters;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Evolução no baú: Dente nível 8 + Coração do Ninho → Olho. Registra no log o que o jogo decidiu e, se o jogo recusar
    /// mesmo com os requisitos cumpridos, libera a evolução.
    /// </summary>
    internal static class Evo
    {
        static string _last;

        public static void Install(Harmony h)
        {
            Patch(h, "HasEvolutionRequirements", nameof(AfterHasRequirements));
            Patch(h, "PullEvolution", nameof(AfterPull));
            Patch(h, "GetAvailableEquipmentForEvolution", nameof(AfterAvailable));
            try
            {
                var g = AccessTools.Method(typeof(VampireSurvivors.TreasureFactory), "GenerateNewPrizes");
                if (g != null) h.Patch(g, postfix: new HarmonyMethod(typeof(Evo), nameof(AfterPrizes)));
                else Mechanics.Log?.LogWarning("Evolução: GenerateNewPrizes não encontrado.");
                var c = AccessTools.Method(typeof(VampireSurvivors.Data.Stage.Treasure), "ClaimPrizes");
                if (c != null) h.Patch(c, postfix: new HarmonyMethod(typeof(Evo), nameof(AfterClaim)));
                else Mechanics.Log?.LogWarning("Evolução: ClaimPrizes não encontrado.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução: ganchos do baú falharam: " + e.Message); }
        }

        // ---------------------------------------------------------------- baú (caminho garantido)
        static Equipment FangMax(CharacterController c)
        {
            var eqs = c?._weaponsManager?.ActiveEquipment;
            if (eqs == null) return null;
            for (int i = 0; i < eqs.Count; i++) if (eqs[i] != null && eqs[i].Type == StarDragonPlugin.Fang && eqs[i].Level >= 8) return eqs[i];
            return null;
        }

        static CharacterController Opener(VampireSurvivors.Data.Stage.Treasure t)
        {
            CharacterController c = null;
            try { c = t?.openingPlayer; } catch { }
            if (c == null) { try { var cs = Object.FindObjectOfType<VampireSurvivors.Framework.GameManager>()?._characters; if (cs != null && cs.Count > 0) c = cs[0]; } catch { } }
            return c;
        }

        /// <summary>Quando o baú sorteia os prêmios: se o Dente está no 8 com o Coração do Ninho, o 1º prêmio vira o Olho.</summary>
        public static void AfterPrizes(VampireSurvivors.Data.Stage.Treasure data, Il2CppSystem.Collections.Generic.List<VampireSurvivors.TreasurePrizeTypePair> __result)
        {
            try
            {
                var c = Opener(data);
                if (c == null || __result == null) return;
                var fang = FangMax(c);
                string list = "";
                for (int i = 0; i < __result.Count; i++) { var pr = __result[i]; if (pr != null) list += $"{pr.prizeType}:{pr.prizeWeapon} "; }
                bool magnet = HasHeart(c);
                Mechanics.Log?.LogDebug($"Baú: prêmios [{list.Trim()}] | Dente nível 8={fang != null}, Coração do Ninho={magnet}");
                if (fang == null || !magnet) return;
                for (int i = 0; i < __result.Count; i++) if (__result[i] != null && __result[i].prizeWeapon == StarDragonPlugin.Eye) return;
                var pair = new VampireSurvivors.TreasurePrizeTypePair();
                pair.prizeType = PrizeType.EVOLUTION;
                pair.prizeWeapon = StarDragonPlugin.Eye;
                pair.Level = 1;
                if (__result.Count > 0) __result[0] = pair; else __result.Add(pair);
                _pendingEvo = c.Pointer;
                Mechanics.Log?.LogDebug("Baú: Olho do Dragão Estelar colocado como prêmio.");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução (prêmios do baú): " + e.Message); }
        }
        static IntPtr _pendingEvo;

        /// <summary>Depois de pegar os prêmios: se o jogo não trocou o Dente pelo Olho, troca aqui.</summary>
        public static void AfterClaim(VampireSurvivors.Data.Stage.Treasure __instance, CharacterController character)
        {
            try
            {
                if (_pendingEvo == IntPtr.Zero) return;
                var c = character ?? Opener(__instance);
                if (c == null) return;
                _pendingEvo = IntPtr.Zero;
                var gm = Object.FindObjectOfType<VampireSurvivors.Framework.GameManager>();
                var eqs = c._weaponsManager?.ActiveEquipment;
                bool hasEye = false, hasFang = false;
                if (eqs != null) for (int i = 0; i < eqs.Count; i++) { if (eqs[i] == null) continue; if (eqs[i].Type == StarDragonPlugin.Eye) hasEye = true; if (eqs[i].Type == StarDragonPlugin.Fang) hasFang = true; }
                if (hasFang && gm != null) { gm._weaponsFacade.RemoveWeapon(StarDragonPlugin.Fang, c, true); }
                if (!hasEye && gm != null) { gm._weaponsFacade.AddWeapon(StarDragonPlugin.Eye, c, false); }
                Mechanics.Log?.LogDebug($"Evolução: Dente → Olho do Dragão Estelar (jogo já tinha feito: {(hasEye && !hasFang)}).");
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução (troca): " + e); }
        }

        static void Patch(Harmony h, string method, string post)
        {
            try
            {
                var m = AccessTools.Method(typeof(LevelUpFactory), method);
                if (m == null) { Mechanics.Log?.LogWarning("Evolução: " + method + " não encontrado."); return; }
                h.Patch(m, postfix: new HarmonyMethod(typeof(Evo), post));
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução: gancho " + method + " falhou: " + e.Message); }
        }

        static bool IsFang(WeaponData d)
        {
            try { return d != null && d.evoInto == ((int)StarDragonPlugin.Eye).ToString(); } catch { return false; }
        }

        public static void AfterHasRequirements(WeaponData data, Il2CppSystem.Collections.Generic.List<Equipment> held, CharacterController characterController, ref bool __result)
        {
            try
            {
                if (!IsFang(data) || held == null) return;
                bool fangMax = false, magnet = false;
                for (int i = 0; i < held.Count; i++)
                {
                    var e = held[i];
                    if (e == null) continue;
                    if (e.Type == StarDragonPlugin.Fang && e.Level >= 8) fangMax = true;
                    if (e.Type == StarDragonPlugin.Heart) magnet = true;
                }
                magnet |= HasHeart(characterController);
                string msg = $"Evolução do Dente: jogo={__result}, Dente nível 8={fangMax}, Coração do Ninho={magnet}";
                if (!__result && fangMax && magnet) { __result = true; msg += " → liberada pelo mod"; }
                if (msg != _last) { _last = msg; Mechanics.Log?.LogDebug(msg); }
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução (requisitos): " + e.Message); }
        }

        /// <summary>Se o Dente estiver no 8 com o Coração do Ninho e o jogo não o listou como evoluível, inclui.</summary>
        public static void AfterAvailable(CharacterController character, Il2CppSystem.Collections.Generic.List<Equipment> __result)
        {
            try
            {
                if (character == null || __result == null) return;
                var eqs = character._weaponsManager?.ActiveEquipment;
                if (eqs == null) return;
                Equipment fang = null;
                for (int i = 0; i < eqs.Count; i++)
                {
                    var e = eqs[i];
                    if (e != null && e.Type == StarDragonPlugin.Fang && e.Level >= 8) fang = e;
                }
                bool magnet = HasHeart(character);
                if (fang == null || !magnet) return;
                for (int i = 0; i < __result.Count; i++) if (__result[i] != null && __result[i].Type == StarDragonPlugin.Fang) return;
                __result.Add(fang);
                if (_last != "add") { _last = "add"; Mechanics.Log?.LogDebug("Evolução do Dente: incluído na lista de evoluções do baú pelo mod."); }
            }
            catch (Exception e) { Mechanics.Log?.LogWarning("Evolução (lista): " + e.Message); }
        }

        static bool HasHeart(CharacterController c)
        {
            try
            {
                if (c == null) return false;
                var acc = c._accessoriesManager?.ActiveEquipment;
                if (acc != null) for (int i = 0; i < acc.Count; i++) if (acc[i] != null && acc[i].Type == StarDragonPlugin.Heart) return true;
                var w = c._weaponsManager?.ActiveEquipment;
                if (w != null) for (int i = 0; i < w.Count; i++) if (w[i] != null && w[i].Type == StarDragonPlugin.Heart) return true;
            }
            catch { }
            return false;
        }

        public static void AfterPull(CharacterController character, WeaponType __result)
        {
            try
            {
                if (__result == StarDragonPlugin.Eye) Mechanics.Log?.LogDebug("Baú: Olho do Dragão Estelar sorteado!");
            }
            catch { }
        }
    }
}
