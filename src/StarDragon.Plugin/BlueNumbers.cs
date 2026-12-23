using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using VampireSurvivors.Objects;

namespace StarDragon
{
    /// <summary>
    /// Números de dano azuis para a execução (o golpe de execução e o dano por segundo do campo).
    /// Antes de causar esse dano, o mod anota a posição do inimigo; quando o jogo vai desenhar o número
    /// naquele ponto no mesmo quadro, ele é trocado por um número especial azul.
    /// </summary>
    internal static class BlueNumbers
    {
        static readonly Color32 Blue = new Color32(110, 200, 255, 255);
        static readonly List<Vector3> _pending = new List<Vector3>();
        static int _frame = -1;
        static bool _failed, _inSpecial;

        public static void Hook(Harmony h)
        {
            try
            {
                var m = AccessTools.Method(typeof(DamageNumberManager), "Spawn");
                if (m == null) { Mechanics.Log?.LogWarning("Números azuis: DamageNumberManager.Spawn não encontrado."); return; }
                h.Patch(m, prefix: new HarmonyMethod(typeof(BlueNumbers), nameof(BeforeSpawn)));
            }
            catch (Exception e) { _failed = true; Mechanics.Log?.LogWarning("Números azuis desligados: " + e.Message); }
        }

        /// <summary>Chamado logo antes de causar dano de execução neste inimigo.</summary>
        public static void Mark(Vector3 pos)
        {
            if (_failed || !StarDragonPlugin.Instance.BlueNumbersOn.Value) return;
            int f = Time.frameCount;
            if (f != _frame) { _frame = f; _pending.Clear(); }
            if (_pending.Count < 256) _pending.Add(pos);
        }

        static bool BeforeSpawn(DamageNumberManager __instance, int __0, Vector3 __1)
        {
            try
            {
                if (_inSpecial || _pending.Count == 0 || Time.frameCount != _frame) return true;
                int hit = -1;
                for (int i = 0; i < _pending.Count; i++)
                    if (((Vector2)(_pending[i] - __1)).sqrMagnitude < 0.36f) { hit = i; break; }
                if (hit < 0) return true;
                _pending.RemoveAt(hit);
                var sig = new VampireSurvivors.Signals.UISignals.CreateSpecialDamageNumberSignal();
                sig.WorldPosition = __1;
                sig.Damage = __0;
                sig.Size = 1f;
                sig.HasCustomColor = true;
                sig.Color = Blue;
                sig.Randomize = true;
                _inSpecial = true;
                try { __instance.AddBobSpecial(sig); } finally { _inSpecial = false; }
                return false; // número normal trocado pelo azul
            }
            catch { _inSpecial = false; return true; }
        }
    }
}
