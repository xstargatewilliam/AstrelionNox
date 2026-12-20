using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using VampireSurvivors.Data;
using VampireSurvivors.Framework;
using VampireSurvivors.Objects;
using VampireSurvivors.Objects.Characters;
using VampireSurvivors.Objects.Weapons;
using VampireSurvivors.UI;
using Object = UnityEngine.Object;

namespace StarDragon
{
    /// <summary>
    /// Mecânica do item, rodando a cada frame: atrai os inimigos dentro da área, executa quem estiver abaixo da taxa
    /// e conta os abates dentro da área (acúmulos). Taxa = abates × PorAbate (sem teto até 100%).
    /// </summary>
    internal static class Mechanics
    {
        public static BepInEx.Logging.ManualLogSource Log;

        sealed class Owner
        {
            public CharacterController Player;
            public IntPtr Key;
            public Vector3 Pos;
            public float Radius;
            public int Level;
            public bool Evolved;
            public SpriteRenderer Rend;
            public Weapon Weapon;
            public readonly List<Field> Fields = new List<Field>();
        }

        /// <summary>Campo gravitacional: a área principal e, no Olho, os dois Dentes que orbitam o personagem.</summary>
        sealed class Field
        {
            public Owner O;
            public Vector3 C;
            public float R, Pull;
            public bool Sat;
        }
        static readonly Dictionary<IntPtr, float> _satAngle = new Dictionary<IntPtr, float>();
        // Armadura dada pelo item, por personagem: guarda quanto já somou para ajustar só a diferença
        sealed class ArmorGiven { public CharacterController Player; public int Amount; }
        static readonly Dictionary<IntPtr, ArmorGiven> _armor = new Dictionary<IntPtr, ArmorGiven>();

        static GameManager _gm;
        static IntPtr _runKey;
        static float _nextFind, _nextClean;
        static bool _storeChecked, _eventHooked, _eventFailed, _loggedRadius;
        static readonly List<Owner> _owners = new List<Owner>();
        static readonly Dictionary<IntPtr, float> _stacks = new Dictionary<IntPtr, float>();
        static readonly HashSet<IntPtr> _countedDying = new HashSet<IntPtr>();
        static int _errors, _evtTotal, _evtArea, _animArea, _execs;
        static float _nextReport;

        static StarDragonPlugin P => StarDragonPlugin.Instance;

        public static float Stacks(IntPtr player) => _stacks.TryGetValue(player, out var n) ? n : 0;
        public static void AddStacks(IntPtr player, float n) => _stacks[player] = Stacks(player) + n;
        internal static bool Bloodline;
        /// <summary>Curva que desacelera: 60% com "AcumulosPara60" acúmulos, ~84% com o dobro, ~94% com o triplo; só encosta em 100% bem depois.</summary>
        public static float Rate(IntPtr player)
        {
            float s = Stacks(player);
            if (s <= 0) return 0;
            float r = 1f - Mathf.Pow(0.4f, s / Mathf.Max(1f, P.StacksFor60.Value));
            return r >= 0.9995f ? 1f : r;
        }

        public static void Update()
        {
            if (P == null || !P.Enabled.Value || _errors > 20) return;
            try { Tick(); _errors = 0; }
            catch (Exception e)
            {
                _errors++;
                if (_errors <= 3) Log?.LogWarning("Dragão Estelar: " + e.Message);
                if (_errors == 21) Log?.LogError("Dragão Estelar desligado nesta sessão (erros seguidos): " + e);
            }
        }

        static void Tick()
        {
            Injector.EnsureSprites(_gm != null && !_gm.WasCollected && _gm._stage != null);
            float now = Time.unscaledTime;
            if (now >= _nextFind)
            {
                _nextFind = now + 1f;
                if (_gm == null || _gm.WasCollected) _gm = Object.FindObjectOfType<GameManager>();
                if (!Injector.Injected && _gm != null && !_gm.WasCollected && _gm._dataManager != null) Injector.Inject(_gm._dataManager);
                if (Injector.Injected) Injector.InjectFactories();
                if (!_eventHooked && !_eventFailed) HookKillEvent();
            }

            bool inRun = _gm != null && !_gm.WasCollected && _gm.gameObject.activeInHierarchy && _gm._stage != null;
            if (!inRun)
            {
                _owners.Clear();
                Hud.Hide();
                if (now >= _nextClean) { _nextClean = now + 5f; CleanSaves(); }
                return;
            }

            if (_gm.Pointer != _runKey)
            {
                _runKey = _gm.Pointer;
                _stacks.Clear(); _countedDying.Clear(); _satAngle.Clear(); _armor.Clear(); Aura.Reset(); Fx.Reset();
                _evtTotal = _evtArea = _animArea = _execs = 0; _nextReport = now + 60f;
                _storeChecked = false; _loggedRadius = false;
            }
            if (!_storeChecked && now >= _nextFind - 0.5f) EnsureInStore();

            FixLevelUpCards();
            try { Bloodline = _gm._arcanaManager != null && _gm._arcanaManager.HasDivineBloodline; } catch { Bloodline = false; }
            TestMode.Update(_gm);
            FindOwners();
            UpdateArmor();
            UpdateHud();
            if (_owners.Count > 0 && now >= _nextReport)
            {
                _nextReport = now + 60f;
                var o0 = _owners[0];
                Log?.LogInfo($"[Dragão] nível {o0.Level}{(o0.Evolved ? " (Olho)" : "")}, raio {o0.Radius:0.00}, acúmulos {Stacks(o0.Key):0} = {Rate(o0.Key) * 100f:0.0}% | abates no jogo {_evtTotal}, na área {_evtArea}+{_animArea}, execuções {_execs}");
            }
            Fx.Update();
            if (_owners.Count == 0) return;
            AffectEnemies(Time.deltaTime);
        }

        // ------------------------------------------------------------ armadura pelos acúmulos
        /// <summary>+1 de Armadura a cada X% da taxa de execução (padrão 15%, teto 6). Soma no ArmorManualIncrease do
        /// personagem só a diferença do que já deu; tira tudo se ele perder o item ou se a opção for desligada.</summary>
        public static int ArmorFor(IntPtr player)
        {
            var p = P;
            if (p == null || !p.ArmorOn.Value) return 0;
            int n = Mathf.FloorToInt(Rate(player) * 100f / Mathf.Max(1f, p.ArmorStep.Value) + 1e-4f);
            return Mathf.Clamp(n, 0, Mathf.Max(0, Mathf.RoundToInt(p.ArmorMax.Value)));
        }

        static void UpdateArmor()
        {
            var seen = new HashSet<IntPtr>();
            foreach (var o in _owners)
            {
                if (o.Player == null || o.Player.WasCollected) continue;
                seen.Add(o.Key);
                if (!_armor.TryGetValue(o.Key, out var g)) _armor[o.Key] = g = new ArmorGiven { Player = o.Player };
                SetArmor(g, ArmorFor(o.Key));
            }
            foreach (var kv in _armor)
                if (!seen.Contains(kv.Key) && kv.Value.Amount != 0) SetArmor(kv.Value, 0);
        }

        static void SetArmor(ArmorGiven g, int want)
        {
            if (g.Amount == want || g.Player == null || g.Player.WasCollected) return;
            try
            {
                g.Player.ArmorManualIncrease = g.Player.ArmorManualIncrease + (want - g.Amount);
                Log?.LogInfo($"[Dragão] armadura do item: {g.Amount:+0;-0;0} → {want:+0;-0;0} (armadura total {g.Player.PArmor():0.#}).");
                g.Amount = want;
            }
            catch (Exception e) { Log?.LogWarning("Armadura do Dragão Estelar: " + e.Message); }
        }

        // ------------------------------------------------------------ quem tem o item
        static void FindOwners()
        {
            _owners.Clear();
            var list = _gm._characters;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var cc = list[i];
                if (cc == null || cc.WasCollected) continue;
                var eqs = cc._weaponsManager?.ActiveEquipment;
                if (eqs == null) continue;
                for (int k = 0; k < eqs.Count; k++)
                {
                    var e = eqs[k];
                    if (e == null || e.WasCollected) continue;
                    var t = e.Type;
                    if (t != StarDragonPlugin.Fang && t != StarDragonPlugin.Eye) continue;
                    var o = new Owner { Player = cc, Key = cc.Pointer, Pos = cc.transform.position, Level = Math.Max(1, e.Level), Evolved = t == StarDragonPlugin.Eye };
                    try { o.Weapon = e.TryCast<Weapon>(); } catch { }
                    o.Radius = RadiusOf(e, o);
                    BuildFields(o);
                    _owners.Add(o);
                    break;
                }
            }
        }

        static float RadiusOf(VampireSurvivors.Objects.Equipment e, Owner o)
        {
            float r = 0;
            try
            {
                var g = e.TryCast<GarlicWeapon>();
                var rend = g != null ? g._Renderer : e.GetComponentInChildren<SpriteRenderer>();
                if (rend != null)
                {
                    r = Aura.Radius(rend);
                    o.Rend = rend;
                    if (P.TintAura.Value) Aura.Apply(rend, o.Evolved, Time.deltaTime);
                }
            }
            catch { }
            if (r <= 0.01f) r = 1.2f * (P.AreaBase.Value + P.AreaPerLevel.Value * (o.Level - 1));
            if (!_loggedRadius) { _loggedRadius = true; Log?.LogInfo($"Raio da área do Dragão Estelar: {r:0.00} (nível {o.Level})."); }
            return r;
        }

        static void BuildFields(Owner o)
        {
            var p = P;
            float pull = o.Evolved ? p.PullEvolved.Value : p.PullBase.Value + p.PullPerLevel.Value * (o.Level - 1);
            o.Fields.Add(new Field { O = o, C = o.Pos, R = o.Radius, Pull = pull });
            Vector3[] sats = null;
            float satR = 0;
            if (o.Evolved)
            {
                // dois Dentes orbitando o personagem, cada um com um campo menor e muito mais forte
                _satAngle.TryGetValue(o.Key, out float ang);
                ang = (ang + p.SatSpeed.Value * Time.deltaTime) % 360f;
                _satAngle[o.Key] = ang;
                float orbit = o.Radius * p.SatOrbit.Value;
                satR = o.Radius * p.SatRadius.Value;
                sats = new Vector3[2];
                for (int i = 0; i < 2; i++)
                {
                    float a = (ang + i * 180f) * Mathf.Deg2Rad;
                    var c = new Vector3(o.Pos.x + Mathf.Cos(a) * orbit, o.Pos.y + Mathf.Sin(a) * orbit, o.Pos.z);
                    sats[i] = c;
                    o.Fields.Add(new Field { O = o, C = c, R = satR, Pull = pull * p.SatPull.Value, Sat = true });
                }
            }
            if (o.Rend != null && P.TintAura.Value) Aura.Satellites(o.Rend, sats, satR, Time.deltaTime);
        }

        static Field BestField(Vector3 pos, out float dist)
        {
            Field best = null; float bestK = float.MaxValue; dist = 0;
            foreach (var o in _owners)
                foreach (var f in o.Fields)
                {
                    float d = Vector2.Distance(pos, f.C);
                    if (d > f.R) continue;
                    float k = d / f.R - (f.Sat ? 0.5f : 0f); // dentro de um Dente, ele manda
                    if (k < bestK) { bestK = k; best = f; dist = d; }
                }
            return best;
        }

        // ------------------------------------------------------------ atrair e executar
        static void AffectEnemies(float dt)
        {
            var enemies = _gm._stage?._spawnedEnemies;
            if (enemies == null) return;
            var p = P;
            for (int i = 0; i < enemies.Count; i++)
            {
                var en = enemies[i];
                if (en == null || en.WasCollected || !en.gameObject.activeInHierarchy) continue;
                Vector3 pos = en.transform.position;
                var field = BestField(pos, out float bestD);
                if (field == null) continue;
                var best = field.O;

                bool dying = false;
                try { dying = en.IsPlayingDeathAnimation(); } catch { }
                if (dying)
                {
                    // morreu dentro da area (por qualquer arma): conta uma vez por morte
                    if (_countedDying.Add(en.Pointer)) { AddStack(best); _animArea++; }
                    continue;
                }
                _countedDying.Remove(en.Pointer); // vivo de novo (inimigos sao reaproveitados pelo jogo)

                // execucao
                float maxHp = 0, hp = 0;
                try { maxHp = en.MaxHp(); hp = en.Hp; } catch { }
                float rate = Rate(best.Key);
                if (maxHp > 0 && hp > 0 && rate > 0 && hp <= rate * maxHp)
                {
                    float factor = BossFactor(en);
                    if (hp <= rate * factor * maxHp)
                    {
                        var wt = best.Evolved ? StarDragonPlugin.Eye : StarDragonPlugin.Fang;
                        // dano igual a vida restante: o jogo conta o dano no relatório e mostra o brilho azul
                        try { en.GetDamaged(hp + 1f, VampireSurvivors.Data.HitVfxType.Blue, 0f, wt, false); _execs++; } catch { }
                        // o relatorio soma o dano registrado na propria arma (como os projeteis fazem)
                        try { best.Weapon?.AddStatsInflictedDamage(hp); } catch { }
                        // Linhagem Divina: execucao conta como retaliacao (+0,5 de Vida Max, como a arcana)
                        if (Bloodline && p.BloodlineHp.Value) { try { _gm._arcanaManager?.IncreaseBloodlineBonus(best.Player); } catch { } }
                        bool alive = true;
                        try { alive = en.Hp > 0 && !en.IsPlayingDeathAnimation(); } catch { }
                        if (alive) { try { en.Kill(wt); } catch { } }
                        Fx.Execute(en, best.Evolved);
                        continue;
                    }
                }

                // atracao: no campo principal, ate o anel da zona segura (nunca para cima do personagem);
                // nos Dentes satelites, ate o centro do Dente (que ja fica longe do personagem)
                float stopAt = field.Sat ? 0.15f : Mathf.Max(0.15f, field.R * Mathf.Clamp01(p.SafeZone.Value));
                if (bestD > stopAt)
                {
                    // chefes resistem: metade da forca; Reaper 1/5 (os mesmos fatores da execucao)
                    float speed = field.Pull * BossFactor(en);
                    // perto do anel a forca diminui aos poucos, para nao tremer na borda
                    float ramp = Mathf.Clamp01((bestD - stopAt) / Mathf.Max(0.05f, field.R * 0.25f));
                    float step = Mathf.Min(speed * ramp * dt, (bestD - stopAt) * 0.5f);
                    var dir = ((Vector2)(field.C - pos)).normalized * step;
                    en.transform.position = new Vector3(pos.x + dir.x, pos.y + dir.y, pos.z);
                    try
                    {
                        var body = en.body;
                        if (body != null)
                        {
                            var bp = body._position;
                            body._position = new Unity.Mathematics.float2(bp.x + dir.x, bp.y + dir.y);
                        }
                    }
                    catch { }
                }
            }
            if (_countedDying.Count > 5000) _countedDying.Clear();
        }

        static float BossFactor(EnemyController en)
        {
            bool boss = false;
            try { boss = en.IsBossEnemy(); } catch { }
            if (!boss) return 1f;
            return IsReaper(en) ? P.ReaperFactor.Value : P.BossFactor.Value;
        }

        static bool IsReaper(EnemyController en)
        {
            try
            {
                var n = en._enemyType.ToString();
                return n.Contains("DEATH") || n.StartsWith("BOSS_XL");
            }
            catch { return false; }
        }

        static void AddStack(Owner o)
        {
            float add = o.Evolved ? 2f : 1f;
            // Linhagem Divina: quanto menos vida, mais cada abate vale (até o dobro com a vida quase zerada)
            if (Bloodline)
            {
                try
                {
                    float max = o.Player.MaxHp();
                    if (max > 0) add *= 1f + Mathf.Clamp01(1f - o.Player.CurrentHp / max);
                }
                catch { }
            }
            _stacks[o.Key] = Stacks(o.Key) + add;
        }

        // ------------------------------------------------------------ abates dentro da area (acumulos)
        static void HookKillEvent()
        {
            try
            {
                EnemyController.add_OnKilledImmediate(DelegateSupport.ConvertDelegate<Il2CppSystem.Action<EnemyController>>(new Action<EnemyController>(OnEnemyKilled)));
                _eventHooked = true;
                Log?.LogInfo("Contagem de abates na área: pelo aviso de morte do jogo.");
            }
            catch (Exception e)
            {
                _eventFailed = true;
                Log?.LogWarning("Aviso de morte indisponível, contando pela animação de morte: " + e.Message);
            }
        }

        static void OnEnemyKilled(EnemyController en)
        {
            try
            {
                if (_owners.Count == 0 || en == null || en.WasCollected) return;
                Vector3 pos = en.transform.position;
                var f = BestField(pos, out _);
                var best = f?.O;
                _evtTotal++;
                if (best != null && _countedDying.Add(en.Pointer)) { AddStack(best); _evtArea++; }
            }
            catch { }
        }

        // ------------------------------------------------------------ level-up e store
        /// <summary>Garante que o item pode sair no level-up desta partida (se nao veio pelo carregamento normal).</summary>
        static void EnsureInStore()
        {
            _storeChecked = true;
            try
            {
                var lf = _gm._levelUpFactory;
                if (lf == null) return;
                try
                {
                    var ul = lf._unlockedWeapons;
                    if (ul != null)
                    {
                        if (!ul.Contains(StarDragonPlugin.Fang)) ul.Add(StarDragonPlugin.Fang);
                        if (!ul.Contains(StarDragonPlugin.Eye)) ul.Add(StarDragonPlugin.Eye);
                    }
                }
                catch { }
                bool has = lf.DoesWeaponStoreContainWeaponType(StarDragonPlugin.Fang);
                bool owned = false;
                var cs = _gm._characters;
                if (cs != null && cs.Count > 0)
                {
                    var eqs = cs[0]._weaponsManager?.ActiveEquipment;
                    if (eqs != null) for (int i = 0; i < eqs.Count; i++) if (eqs[i] != null && (eqs[i].Type == StarDragonPlugin.Fang || eqs[i].Type == StarDragonPlugin.Eye)) owned = true;
                }
                if (!has && !owned && cs != null && cs.Count > 0)
                {
                    lf.RemoveFromExcluded(StarDragonPlugin.Fang);
                    lf.AddToStore(StarDragonPlugin.Fang, cs[0]);
                    has = lf.DoesWeaponStoreContainWeaponType(StarDragonPlugin.Fang);
                }
                Log?.LogInfo($"Dente de Dragão Estelar no sorteio do level-up: {(has ? "sim" : "não")}" + (owned ? " (já está com você)" : "") + ".");
            }
            catch (Exception e) { Log?.LogWarning("Sorteio do level-up: " + e.Message); }
        }

        /// <summary>Se a carta do level-up nao achar o icone, coloca o nosso.</summary>
        static void FixLevelUpCards()
        {
            if (Injector.FangSprite == null) return;
            var page = _levelPage;
            if (page == null || page.WasCollected)
            {
                if (Time.unscaledTime < _nextPageFind) return;
                _nextPageFind = Time.unscaledTime + 1f;
                _levelPage = page = Object.FindObjectOfType<LevelUpPage>(true);
                if (page == null) return;
            }
            if (!page.gameObject.activeInHierarchy) return;
            var cards = page.GetComponentsInChildren<VampireSurvivors.LevelUpItemUI>(false);
            if (cards == null) return;
            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                if (c == null) continue;
                var t = c._type;
                if (t != StarDragonPlugin.Fang && t != StarDragonPlugin.Eye) continue;
                var sp = t == StarDragonPlugin.Eye && Injector.EyeSprite != null ? Injector.EyeSprite : Injector.FangSprite;
                if (c._Icon != null && c._Icon.sprite != sp) c._Icon.sprite = sp;
                // nas cartas de nivel (nao na de item novo), avisa que a atracao tambem aumenta
                try
                {
                    if (t == StarDragonPlugin.Fang && !c._isNew && c._Description != null)
                    {
                        string txt = c._Description.text ?? "";
                        string add = PullText();
                        if (!txt.Contains(add)) c._Description.text = txt.TrimEnd() + " " + add;
                    }
                }
                catch { }
            }
        }
        static string PullText()
        {
            int pct = Mathf.RoundToInt(100f * P.PullPerLevel.Value / Mathf.Max(0.01f, P.PullBase.Value));
            string lang = "";
            try { lang = (I2.Loc.LocalizationManager.CurrentLanguageCode ?? "").ToLowerInvariant(); } catch { }
            return lang.StartsWith("pt") ? $"Atração aumenta em {pct}%." : $"Pull strength increases by {pct}%.";
        }

        static LevelUpPage _levelPage;
        static float _nextPageFind;

        // ------------------------------------------------------------ save
        static void CleanSaves()
        {
            try
            {
                var recap = Object.FindObjectOfType<RecapPage>();
                if (recap != null) Injector.CleanSave(recap._playerOptions);
                var opt = Object.FindObjectOfType<OptionsController>(true);
                if (opt != null) Injector.CleanSave(opt._playerOptions);
            }
            catch { }
        }

        // ------------------------------------------------------------ contador na tela (HUD do jogo)
        static void UpdateHud()
        {
            if (!P.ShowHud.Value || _owners.Count == 0) { Hud.Update(null, false); return; }
            string txt = "";
            bool evo = false;
            for (int i = 0; i < _owners.Count; i++)
            {
                var o = _owners[i];
                if (i > 0) txt += "  ";
                if (_owners.Count > 1) txt += $"P{i + 1} ";
                txt += $"{Rate(o.Key) * 100f:0.0}%";
                evo |= o.Evolved;
            }
            Hud.Update(txt, evo);
        }

        public static void OnGUI() { TestMode.OnGUI(); }
    }
}
