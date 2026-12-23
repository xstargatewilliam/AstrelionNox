using System;
using System.Collections.Generic;
using System.Linq;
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
            public float Weight = 1f;   // quanto um abate aqui vale para a execução (filhotes: 1, 0,5, 0,25)
            public bool Pup;            // campo de um filhote do Astrelion Nox
        }
        static readonly List<(Vector3 c, float w)> _pupTmp = new List<(Vector3 c, float w)>();

        /// <summary>Raio do campo do Dente deste personagem (0 se ele não tem o item).</summary>
        public static float FieldRadius(CharacterController cc)
        {
            if (cc == null) return 0f;
            foreach (var o in _owners) if (o.Key == cc.Pointer) return o.Radius;
            return 0f;
        }
        static readonly Dictionary<IntPtr, float> _satAngle = new Dictionary<IntPtr, float>();
        // Armadura dada pelo item, por personagem: guarda quanto já somou para ajustar só a diferença
        sealed class ArmorGiven { public CharacterController Player; public int Amount; }
        static readonly Dictionary<IntPtr, ArmorGiven> _armor = new Dictionary<IntPtr, ArmorGiven>();

        static GameManager _gm;

        public static GameManager Game => _gm;
        static IntPtr _runKey;
        static float _nextFind, _nextClean;
        static bool _storeChecked, _eventHooked, _eventFailed, _loggedRadius;
        static readonly List<Owner> _owners = new List<Owner>();
        static readonly Dictionary<IntPtr, float> _stacks = new Dictionary<IntPtr, float>();
        static readonly HashSet<IntPtr> _countedDying = new HashSet<IntPtr>();
        static int _errors, _evtTotal, _evtArea, _animArea, _execs;
        static readonly Dictionary<IntPtr, int> _bloodGiven = new Dictionary<IntPtr, int>(); // IX: execuções que já deram Vida Máx
        static float _nextReport;

        static StarDragonPlugin P => StarDragonPlugin.Instance;

        public static float Stacks(IntPtr player) => _stacks.TryGetValue(player, out var n) ? n : 0;
        public static void AddStacks(IntPtr player, float n) => _stacks[player] = Stacks(player) + n;
        internal static bool Bloodline, Astronomia, Sarabande, MadGroove;
        static float _grooveClock, _grooveLeft, _healBudget, _noxPullLeft, _dmgClock;
        /// <summary>Astrelion Nox + Pentagrama: começa um puxão do mapa inteiro.</summary>
        public static void StartNoxPull(float seconds) { _noxPullLeft = Mathf.Max(_noxPullLeft, seconds); Log?.LogDebug("[Dragão] Astrelion Nox: Pentagrama puxa o mapa."); }
        static bool _loggedArcanas;
        /// <summary>Curva que desacelera: 60% com "AcumulosPara60" acúmulos, ~84% com o dobro, ~94% com o triplo; para em 95%.</summary>
        public static float Rate(IntPtr player)
        {
            float start = Mathf.Max(0f, P.StartRate.Value) / 100f;   // o item já começa em 0,01%
            float s = Stacks(player);
            if (s <= 0) return start;
            float r = 1f - Mathf.Pow(0.4f, s / Mathf.Max(1f, P.StacksFor60.Value));
            r = Mathf.Max(r, start);
            return Mathf.Min(r, Mathf.Clamp01(P.RateCap.Value));
        }

        /// <summary>Texto da taxa: duas casas abaixo de 1% (0,01%), uma casa acima (18,7%).</summary>
        public static string RateText(float r) => r * 100f < 1f ? $"{r * 100f:0.00}%" : $"{r * 100f:0.0}%";

        // ------------------------------------------------------------ arcanas
        static void ReadArcanas()
        {
            bool bl = false, astro = false, sara = false, groove = false;
            try
            {
                var am = _gm._arcanaManager;
                if (am != null)
                {
                    bl = am.HasDivineBloodline;
                    var act = am.ActiveArcanas;
                    if (act != null)
                    {
                        astro = act.Contains(ArcanaType.T21_BLOODY);
                        sara = act.Contains(ArcanaType.T06_SARABANDE);
                        groove = act.Contains(ArcanaType.T08_MAD_FOREST);
                    }
                }
            }
            catch { }
            Bloodline = bl;
            Astronomia = astro && P.AstroOn.Value;
            Sarabande = sara && P.SarabandeOn.Value;
            MadGroove = groove && P.GrooveOn.Value;
            if (!_loggedArcanas && (bl || astro || sara || groove))
            {
                _loggedArcanas = true;
                Log?.LogDebug($"[Dragão] arcanas com efeito no item: IX {(bl ? "sim" : "não")}, XXI {(Astronomia ? "sim" : "não")}, VI {(Sarabande ? "sim" : "não")}, VIII {(MadGroove ? "sim" : "não")}.");
            }
        }

        /// <summary>XXI: o raio cresce com o Magnetismo acima de 30.</summary>
        static float AstroRadiusMul(CharacterController cc)
        {
            if (!Astronomia || cc == null) return 1f;
            float mag = 0;
            try { mag = cc.PlayerStats.Magnet.GetValue(); } catch { }
            float add = Mathf.Clamp(Mathf.Max(0f, mag - 30f) / 100f * P.AstroRadius.Value, 0f, Mathf.Max(0f, P.AstroRadiusMax.Value));
            return 1f + add;
        }

        /// <summary>XXI: 1 Dente extra no Olho por ponto de Quantidade.</summary>
        static int AstroExtraFangs(CharacterController cc)
        {
            if (!Astronomia || cc == null) return 0;
            float amt = 0;
            try { amt = cc.PAmount(); } catch { }
            return Mathf.Clamp(Mathf.FloorToInt(amt + 1e-3f), 0, Mathf.Max(0, P.AstroExtraFangs.Value));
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
                if (Injector.Injected && _gm != null && !_gm.WasCollected) Nox.PatchData(_gm._dataManager);
                if (!Injector.Injected && _gm != null && !_gm.WasCollected && _gm._dataManager != null) Injector.Inject(_gm._dataManager);
                if (Injector.Injected) Injector.InjectFactories();
                if (!_eventHooked && !_eventFailed) HookKillEvent();
            }

            bool inRun = _gm != null && !_gm.WasCollected && _gm.gameObject.activeInHierarchy && _gm._stage != null;
            if (!inRun)
            {
                _owners.Clear();
                Hud.Hide();
                Nest.Reset();
                if (now >= _nextClean) { _nextClean = now + 5f; CleanSaves(); }
                return;
            }

            if (_gm.Pointer != _runKey)
            {
                _runKey = _gm.Pointer;
                _stacks.Clear(); _bloodGiven.Clear(); _countedDying.Clear(); _satAngle.Clear(); _armor.Clear(); Aura.Reset(); Fx.Reset();
                _evtTotal = _evtArea = _animArea = _execs = 0; _nextReport = now + 60f;
                _storeChecked = false; _loggedRadius = false; _loggedArcanas = false;
                _grooveClock = 0; _grooveLeft = 0; _noxPullLeft = 0; _dmgClock = 0; Nox.ResetRun(); Nest.Reset();
            }
            if (!_storeChecked && now >= _nextFind - 0.5f) EnsureInStore();

            FixLevelUpCards();
            ReadArcanas();
            Nox.Update(_gm);
            FindOwners();
            Nest.Update(_gm, Time.deltaTime);
            UpdateArmor();
            UpdateHud();
            if (_owners.Count > 0 && now >= _nextReport)
            {
                _nextReport = now + 60f;
                var o0 = _owners[0];
                Log?.LogDebug($"[Dragão] nível {o0.Level}{(o0.Evolved ? " (Olho)" : "")}, raio {o0.Radius:0.00}, acúmulos {Stacks(o0.Key):0} = {RateText(Rate(o0.Key))} | abates no jogo {_evtTotal}, na área {_evtArea}+{_animArea}, execuções {_execs}");
            }
            Breath.Update();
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
                Log?.LogDebug($"[Dragão] armadura do item: {g.Amount:+0;-0;0} → {want:+0;-0;0} (armadura total {g.Player.PArmor():0.#}).");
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
                    float mul = AstroRadiusMul(o.Player);
                    Aura.RadiusMul = mul;   // o desenho acompanha o raio maior da XXI
                    r = Aura.Radius(rend) * mul;
                    o.Rend = rend;
                    if (P.TintAura.Value) Aura.Apply(rend, o.Evolved, Time.deltaTime);
                }
            }
            catch { }
            if (r <= 0.01f) r = 1.2f * (P.AreaBase.Value + P.AreaPerLevel.Value * (o.Level - 1));
            if (!_loggedRadius)
            {
                _loggedRadius = true;
                float mag = 0, amt = 0;
                try { mag = o.Player.PlayerStats.Magnet.GetValue(); amt = o.Player.PAmount(); } catch { }
                Log?.LogDebug($"Raio da área do Dragão Estelar: {r:0.00} (nível {o.Level}; Magnetismo {mag:0.#}, Quantidade {amt:0.#}).");
            }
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
                int n = 2 + AstroExtraFangs(o.Player);   // XXI: mais Dentes com Quantidade
                sats = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float a = (ang + i * 360f / n) * Mathf.Deg2Rad;
                    var c = new Vector3(o.Pos.x + Mathf.Cos(a) * orbit, o.Pos.y + Mathf.Sin(a) * orbit, o.Pos.z);
                    sats[i] = c;
                    o.Fields.Add(new Field { O = o, C = c, R = satR, Pull = pull * p.SatPull.Value, Sat = true });
                }
            }
            if (o.Rend != null && P.TintAura.Value) Aura.Satellites(o.Rend, sats, satR, Time.deltaTime, Nox.Is(o.Player));
            // filhotes do Astrelion Nox: o mesmo campo principal, com outro centro
            _pupTmp.Clear();
            Nest.PupFields(o.Player, _pupTmp);
            float pupPull = pull * Mathf.Max(0f, P.NestPupPull.Value);
            if (_pupTmp.Count > 0 && Nox.HeartLevel(o.Player) >= 2) pupPull *= 1f + Mathf.Max(0f, P.HeartPull.Value); // Coração do Ninho nível 2
            foreach (var (c, w) in _pupTmp) o.Fields.Add(new Field { O = o, C = c, R = o.Radius, Pull = pupPull, Weight = w, Pup = true });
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
            // VIII Mad Groove: a cada 2 min, um pulso de 2 s traz os inimigos de fora até o anel
            bool pulse = false;
            if (MadGroove)
            {
                _grooveClock += dt;
                if (_grooveClock >= Mathf.Max(5f, p.GrooveInterval.Value))
                {
                    _grooveClock = 0; _grooveLeft = Mathf.Max(0.1f, p.GrooveDuration.Value);
                    Log?.LogDebug("[Dragão] Mad Groove: pulso gravitacional.");
                }
                if (_grooveLeft > 0) { _grooveLeft -= dt; pulse = true; }
            }
            // dano por tique: a cada X s, cada inimigo na área perde a % de execução da vida MÁXIMA dele
            bool dmgTick = false; float tickLen = Mathf.Max(0.1f, p.TickSeconds.Value);
            if (p.TickDamageOn.Value) { _dmgClock += dt; if (_dmgClock >= tickLen) { _dmgClock -= tickLen; if (_dmgClock > tickLen) _dmgClock = 0; dmgTick = true; } }
            bool noxPull = false;
            if (_noxPullLeft > 0) { _noxPullLeft -= dt; noxPull = true; }
            _healBudget = Mathf.Min(_healBudget + dt * Mathf.Max(0f, p.SarabandePerSec.Value), Mathf.Max(1f, p.SarabandePerSec.Value));
            for (int i = 0; i < enemies.Count; i++)
            {
                var en = enemies[i];
                if (en == null || en.WasCollected || !en.gameObject.activeInHierarchy) continue;
                Vector3 pos = en.transform.position;
                var field = BestField(pos, out float bestD);
                if (field == null)
                {
                    if (noxPull && !IsBoss(en)) PulsePull(en, pos, dt, p.NoxPullForce.Value);
                    else if (pulse) PulsePull(en, pos, dt, p.GroovePull.Value);
                    continue;
                }
                var best = field.O;

                bool dying = false;
                try { dying = en.IsPlayingDeathAnimation(); } catch { }
                if (dying)
                {
                    // morreu dentro da area (por qualquer arma): conta uma vez por morte
                    if (_countedDying.Add(en.Pointer)) { AddStack(best, field.Weight); _animArea++; }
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
                        BlueNumbers.Mark(pos);
                        try { en.GetDamaged(hp + 1f, VampireSurvivors.Data.HitVfxType.Blue, 0f, wt, false); _execs++; } catch { }
                        // o relatorio soma o dano registrado na propria arma (como os projeteis fazem)
                        try { best.Weapon?.AddStatsInflictedDamage(hp); } catch { }
                        // Linhagem Divina: execucao conta como retaliacao (+0,5 de Vida Max, como a arcana)
                        // (teto: só as primeiras execuções da partida dão Vida Máx, para não crescer sem fim)
                        if (Bloodline && p.BloodlineHp.Value)
                        {
                            _bloodGiven.TryGetValue(best.Key, out int bg);
                            if (bg < Mathf.Max(0, p.BloodlineMaxExecs.Value))
                            {
                                _bloodGiven[best.Key] = bg + 1;
                                try { _gm._arcanaManager?.IncreaseBloodlineBonus(best.Player); } catch { }
                            }
                        }
                        // VI Sarabanda: cada execução cura; a própria carta dobra e fere quem estiver perto
                        if (Sarabande && _healBudget >= 1f && p.SarabandeHeal.Value > 0)
                        {
                            _healBudget -= 1f;
                            try { best.Player.RecoverHp(p.SarabandeHeal.Value, false, false, null, new Il2CppSystem.Nullable<WeaponType>(wt)); } catch { }
                        }
                        bool alive = true;
                        try { alive = en.Hp > 0 && !en.IsPlayingDeathAnimation(); } catch { }
                        if (alive) { try { en.Kill(wt); } catch { } }
                        Fx.Execute(en, best.Evolved);
                        Sfx.Play(best.Evolved ? Sfx.Kind.ExecEye : Sfx.Kind.ExecFang);
                        continue;
                    }
                }

                // dano por tique: separado da execução. 1% da vida máxima por segundo, +0,25% por nível (Olho: 3%)
                if (dmgTick && maxHp > 0 && hp > 0 && !IsReaper(en))
                {
                    float dmg = maxHp * TickPct(best) * BossFactor(en) * Mathf.Max(0f, p.TickDamageMul.Value) * tickLen;
                    bool boss = false; try { boss = en.IsBossEnemy(); } catch { }
                    if (boss) dmg = Mathf.Min(dmg, maxHp * p.BossTickCap.Value * tickLen); // chefes: no máximo 1%/s
                    // filhotes: dano mínimo fixo por segundo, que sobe com o nível do Dente (o Olho conta como nível 10)
                    if (field.Pup && p.NestPupDamage.Value > 0)
                    {
                        int lvl = best.Evolved ? 10 : best.Level;
                        dmg = Mathf.Max(dmg, (p.NestPupDamage.Value + (lvl - 1)) * tickLen);
                    }
                    // Coração do Ninho nível 3: +10% de dano nos campos dos filhotes
                    if (field.Pup && Nox.HeartLevel(best.Player) >= 3) dmg *= 1f + Mathf.Max(0f, p.HeartDamage.Value);
                    if (dmg > 0)
                    {
                        var wt = best.Evolved ? StarDragonPlugin.Eye : StarDragonPlugin.Fang;
                        BlueNumbers.Mark(pos);
                        try { en.GetDamaged(dmg, VampireSurvivors.Data.HitVfxType.Blue, 0f, wt, false); } catch { }
                        try { best.Weapon?.AddStatsInflictedDamage(Mathf.Min(dmg, hp)); } catch { }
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

        /// <summary>Pulso da VIII: puxa o inimigo de fora da área até o anel da zona segura do dono mais perto.</summary>
        static bool IsBoss(EnemyController en)
        {
            try { return en.IsBossEnemy() || IsReaper(en); } catch { return false; }
        }

        static void PulsePull(EnemyController en, Vector3 pos, float dt, float force)
        {
            Owner near = null; float nd = float.MaxValue;
            foreach (var o in _owners) { float d = Vector2.Distance(pos, o.Pos); if (d < nd) { nd = d; near = o; } }
            if (near == null) return;
            float stopAt = Mathf.Max(0.15f, near.Radius * Mathf.Clamp01(P.SafeZone.Value));
            if (nd <= stopAt) return;
            float step = Mathf.Min(force * BossFactor(en) * dt, (nd - stopAt) * 0.5f);
            var dir = ((Vector2)(near.Pos - pos)).normalized * step;
            en.transform.position = new Vector3(pos.x + dir.x, pos.y + dir.y, pos.z);
            try
            {
                var body = en.body;
                if (body != null) { var bp = body._position; body._position = new Unity.Mathematics.float2(bp.x + dir.x, bp.y + dir.y); }
            }
            catch { }
        }

        /// <summary>Dano por segundo do campo, em fração da vida máxima: 1% no nível 1, +0,25% por nível; o Olho, 3%.</summary>
        static float TickPct(Owner o)
        {
            var p = P;
            if (o.Evolved) return Mathf.Max(0f, p.TickEye.Value);
            return Mathf.Max(0f, p.TickBase.Value + p.TickPerLevel.Value * (Mathf.Max(1, o.Level) - 1));
        }

        internal static float BossFactor(EnemyController en)
        {
            bool boss = false;
            try { boss = en.IsBossEnemy(); } catch { }
            if (!boss) return 1f;
            return IsReaper(en) ? P.ReaperFactor.Value : P.BossFactor.Value;
        }

        internal static bool IsReaper(EnemyController en)
        {
            try
            {
                var n = en._enemyType.ToString();
                return n.Contains("DEATH") || n.StartsWith("BOSS_XL");
            }
            catch { return false; }
        }

        static void AddStack(Owner o, float weight = 1f)
        {
            float add = (o.Evolved ? 2f : 1f) * weight;
            add *= Nox.StackMul(o.Player); // Astrelion Nox: acúmulos 25% mais rápidos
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
                Log?.LogDebug("Contagem de abates na área: pelo aviso de morte do jogo.");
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
                if (best != null && _countedDying.Add(en.Pointer)) { AddStack(best, f.Weight); _evtArea++; }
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
                        if (!ul.Contains(StarDragonPlugin.Heart)) ul.Add(StarDragonPlugin.Heart);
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
                Log?.LogDebug($"Dente de Dragão Estelar no sorteio do level-up: {(has ? "sim" : "não")}" + (owned ? " (já está com você)" : "") + ".");
                // Coração do Ninho (item passivo)
                try
                {
                    bool hHas = lf.DoesWeaponStoreContainWeaponType(StarDragonPlugin.Heart);
                    bool hOwned = cs != null && cs.Count > 0 && Nox.HeartLevel(cs[0]) > 0;
                    if (!hHas && !hOwned && cs != null && cs.Count > 0)
                    {
                        lf.RemoveFromExcluded(StarDragonPlugin.Heart);
                        lf.AddToStore(StarDragonPlugin.Heart, cs[0]);
                        hHas = lf.DoesWeaponStoreContainWeaponType(StarDragonPlugin.Heart);
                    }
                    Log?.LogDebug($"Coração do Ninho no sorteio do level-up: {(hHas ? "sim" : "não")}" + (hOwned ? " (já está com você)" : "") + ".");
                }
                catch (Exception e) { Log?.LogWarning("Sorteio do Coração do Ninho: " + e.Message); }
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
                if (t == StarDragonPlugin.Heart) { HeartCard(c); continue; }
                if (t != StarDragonPlugin.Fang && t != StarDragonPlugin.Eye) continue;
                var sp = t == StarDragonPlugin.Eye && Injector.EyeSprite != null ? Injector.EyeSprite : Injector.FangSprite;
                if (c._Icon != null && c._Icon.sprite != sp) c._Icon.sprite = sp;
                // nas cartas de nivel (nao na de item novo), avisa que a atracao tambem aumenta
                try
                {
                    if (t == StarDragonPlugin.Fang && !c._isNew && c._Description != null)
                    {
                        // a informação do item fica dividida entre os níveis, como nas outras armas
                        int lvl = 0;
                        try { var lt = c._Level != null ? c._Level.text : ""; lvl = int.Parse(new string((lt ?? "").Where(char.IsDigit).ToArray())); } catch { }
                        string txt = c._Description.text ?? "";
                        string add = PullText();
                        if (lvl == 2 && P.ArmorOn.Value) add += " " + ArmorText();
                        if (!txt.Contains(PullText())) c._Description.text = txt.TrimEnd() + " " + add;
                    }
                }
                catch { }
            }
        }
        /// <summary>Carta do Coração do Ninho: ícone próprio e, em cada nível, o efeito que ele libera no ninho.</summary>
        static void HeartCard(VampireSurvivors.LevelUpItemUI c)
        {
            try
            {
                if (Injector.HeartSprite != null && c._Icon != null && c._Icon.sprite != Injector.HeartSprite) c._Icon.sprite = Injector.HeartSprite;
                if (c._Description == null) return;
                int lvl = 1;
                if (!c._isNew)
                {
                    try { var lt = c._Level != null ? c._Level.text : ""; lvl = int.Parse(new string((lt ?? "").Where(char.IsDigit).ToArray())); } catch { }
                }
                string txt = HeartLevelText(Mathf.Clamp(lvl, 1, 5));
                if (c._Description.text != txt) c._Description.text = txt;
            }
            catch { }
        }

        static string HeartLevelText(int lvl)
        {
            bool pt = Pt();
            string bonus = pt ? "Área e Duração +4%." : "Area and Duration +4%.";
            string nest = lvl switch
            {
                1 => pt ? "Astrelion: filhotes ficam 10% mais tempo. Evolui o Dente no nível 8." : "Astrelion: hatchlings stay 10% longer. Evolves the Fang at level 8.",
                2 => pt ? "Astrelion: filhotes puxam 10% mais forte." : "Astrelion: hatchlings pull 10% harder.",
                3 => pt ? "Astrelion: campos dos filhotes causam 10% mais dano." : "Astrelion: hatchling fields deal 10% more damage.",
                4 => pt ? "Astrelion: ovos chocam 10% mais rápido." : "Astrelion: eggs hatch 10% faster.",
                _ => pt ? "Astrelion: +1 filhote no ninho." : "Astrelion: +1 hatchling in the nest.",
            };
            return bonus + " " + nest;
        }

        /// <summary>O jogo está em português?</summary>
        internal static bool Pt()
        {
            try { return (I2.Loc.LocalizationManager.CurrentLanguageCode ?? "").ToLowerInvariant().StartsWith("pt"); } catch { return false; }
        }

        static string PullText()
        {
            int pct = Mathf.RoundToInt(100f * P.PullPerLevel.Value / Mathf.Max(0.01f, P.PullBase.Value));
            string lang = "";
            try { lang = (I2.Loc.LocalizationManager.CurrentLanguageCode ?? "").ToLowerInvariant(); } catch { }
            return lang.StartsWith("pt") ? $"Atração aumenta em {pct}%." : $"Pull strength increases by {pct}%.";
        }

        static string ArmorText()
        {
            string lang = "";
            try { lang = (I2.Loc.LocalizationManager.CurrentLanguageCode ?? "").ToLowerInvariant(); } catch { }
            string passo = $"{P.ArmorStep.Value:0.#}";
            return lang.StartsWith("pt") ? $"+1 de Armadura a cada {passo}% de execução." : $"+1 Armor every {passo}% execution.";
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
        /// <summary>Painel: armadura dada pela execução e, no Astrelion, as rerrolagens da execução (1 + até 4).</summary>
        static void UpdatePanelExtras()
        {
            bool pt = Pt();
            string armor = null, rerolls = null;
            if (_owners.Count > 0 && P.ArmorOn.Value)
            {
                int a = ArmorFor(_owners[0].Key);
                armor = pt ? $"Armadura +{a}" : $"Armor +{a}";
            }
            CharacterController nox = null;
            foreach (var o in _owners) if (o.Player != null && Nox.Is(o.Player)) { nox = o.Player; break; }
            if (nox != null)
            {
                int max = 1 + Mathf.Max(0, P.NoxRerollMax.Value);
                int have = Mathf.Min(max, 1 + Nox.RerollsGiven(nox));
                rerolls = pt ? $"Rerrolagens {have}/{max}" : $"Rerolls {have}/{max}";
            }
            Hud.UpdateExtras(armor, rerolls);
        }

        static void UpdateHud()
        {
            if (!P.ShowHud.Value) { Hud.Update(null, false); Hud.UpdateNest(null, false); Hud.UpdateExtras(null, null); return; }
            Hud.UpdateNest(Nest.HudText(out bool sleeping), sleeping);
            UpdatePanelExtras();
            if (_owners.Count == 0) { Hud.Update(null, false); return; }
            string txt = "";
            bool evo = false;
            for (int i = 0; i < _owners.Count; i++)
            {
                var o = _owners[i];
                if (i > 0) txt += "  ";
                if (_owners.Count > 1) txt += $"P{i + 1} ";
                txt += RateText(Rate(o.Key));
                evo |= o.Evolved;
            }
            Hud.Update(txt, evo);
        }

    }
}
