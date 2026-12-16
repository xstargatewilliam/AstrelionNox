using System;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects;
using VampireSurvivors.Objects.Pickups;

namespace StarDragon
{
    /// <summary>
    /// Modo de teste (desligado ao abrir o jogo). Ctrl+F10 liga/desliga. Com ele ligado:
    ///  F5 invencível · F6 Dente +1 nível · Shift+F6 +500 acúmulos · F7 dá o Orbímã · F11 baú ao lado do personagem.
    /// </summary>
    internal static class TestMode
    {
        public static bool On;
        static bool _invul;
        static string _msg;
        static float _msgUntil;
        static GUIStyle _style;

        static bool Ctrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        public static void Update(GameManager gm)
        {
            try
            {
                if (Ctrl && Input.GetKeyDown(KeyCode.F10))
                {
                    On = !On;
                    if (!On && _invul) SetInvul(gm, false);
                    Say(On ? "MODO TESTE ligado  (F5 invencível · F6 Dente +1 · Shift+F6 +500 acúmulos · F7 Orbímã · F11 baú)" : "Modo teste desligado");
                    Mechanics.Log?.LogInfo("Modo teste: " + (On ? "ligado" : "desligado"));
                }
                if (!On || gm == null) return;
                var cs = gm._characters;
                if (cs == null || cs.Count == 0 || cs[0] == null) return;
                var cc = cs[0];

                if (Input.GetKeyDown(KeyCode.F5)) { SetInvul(gm, !_invul); Say(_invul ? "Invencível" : "Invencibilidade desligada"); }

                if (Input.GetKeyDown(KeyCode.F6))
                {
                    if (Shift) { Mechanics.AddStacks(cc.Pointer, 500); Say("+500 acúmulos"); }
                    else
                    {
                        var fang = Find(cc._weaponsManager?.ActiveEquipment, StarDragonPlugin.Fang);
                        if (fang == null)
                        {
                            gm._weaponsFacade.AddWeapon(StarDragonPlugin.Fang, cc, true);
                            Say("Dente adicionado (nível 1)");
                        }
                        else if (fang.Level < 8) { fang.LevelUp(false); Say("Dente nível " + fang.Level); }
                        else Say("Dente já está no nível 8 — pegue o Orbímã (F7) e abra um baú (F11)");
                    }
                }

                if (Input.GetKeyDown(KeyCode.F7))
                {
                    var mag = Find(cc._accessoriesManager?.ActiveEquipment, WeaponType.MAGNET);
                    if (mag == null) { gm._accessoriesFacade.AddAccessory(WeaponType.MAGNET, cc, true); Say("Orbímã adicionado"); }
                    else Say("Já tem Orbímã");
                }

                if (Input.GetKeyDown(KeyCode.F11))
                {
                    var p = cc.transform.position;
                    PickupManager.CreatePickup(new Vector2(p.x + 0.6f, p.y), ItemType.TREASURE, false);
                    Say("Baú criado ao lado do personagem");
                }
            }
            catch (Exception e) { Say("Modo teste: " + e.Message); Mechanics.Log?.LogWarning("Modo teste: " + e); }
        }

        static Equipment Find(Il2CppSystem.Collections.Generic.List<Equipment> list, WeaponType t)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].Type == t) return list[i];
            return null;
        }

        static void SetInvul(GameManager gm, bool on)
        {
            _invul = on;
            var cs = gm?._characters;
            if (cs == null) return;
            for (int i = 0; i < cs.Count; i++) { try { cs[i]?.SetPermanentInvulnerability(on); } catch { } }
        }

        static void Say(string m) { _msg = m; _msgUntil = Time.unscaledTime + 4f; }

        public static void OnGUI()
        {
            if (!On && Time.unscaledTime > _msgUntil) return;
            try
            {
                if (_style == null) { _style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; _style.normal.textColor = new Color(1f, 0.85f, 0.4f); }
                _style.fontSize = Mathf.Max(11, Screen.height / 70);
                float y = Screen.height - _style.fontSize * 2.6f;
                if (On) GUI.Label(new Rect(8, y, Screen.width, _style.fontSize + 6), "MODO TESTE" + (_invul ? " · invencível" : ""), _style);
                if (Time.unscaledTime <= _msgUntil) GUI.Label(new Rect(8, y + _style.fontSize + 4, Screen.width, _style.fontSize + 6), _msg, _style);
            }
            catch { }
        }
    }
}
