using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using VampireSurvivors.Data;

namespace StarDragon
{
    /// <summary>
    /// Dente de Dragão Estelar — arma nova para Vampire Survivors (by Abaddon Blackstar).
    /// Cria uma área em volta do personagem que puxa os inimigos para o centro e executa quem estiver abaixo de X% da vida.
    /// X cresce com cada inimigo morto dentro da área. Nível 8 + Atrator = Olho do Dragão Estelar (acumula em dobro).
    /// </summary>
    [BepInPlugin(Guid, "StarDragon", Version)]
    public sealed class StarDragonPlugin : BasePlugin
    {
        public const string Guid = "abaddon.stardragon";
        public const string Version = "0.3.2";

        /// <summary>Ids novos (fora da lista do jogo). Numeros altos para nao colidir com armas futuras.</summary>
        public static readonly WeaponType Fang = (WeaponType)77001;
        public static readonly WeaponType Eye = (WeaponType)77002;
        public static readonly WeaponType Breath = (WeaponType)77003; // Sopro Estelar (Astrelion Nox)

        internal static StarDragonPlugin Instance;
        internal string Dir;

        // ajuste fino (BepInEx\config\abaddon.stardragon.cfg)
        internal ConfigEntry<bool> Enabled;
        internal ConfigEntry<float> StacksFor60, SatOrbit, SatRadius, SatPull, SatSpeed;
        internal ConfigEntry<float> BossFactor, ReaperFactor;
        internal ConfigEntry<float> PullBase, PullPerLevel, PullEvolved, SafeZone, ArmorStep, ArmorMax;
        internal ConfigEntry<bool> ArmorOn;
        internal ConfigEntry<float> AreaBase, AreaPerLevel, EvoArea;
        internal ConfigEntry<int> Rarity;
        internal ConfigEntry<bool> ShowHud, TintAura, BloodlineHp;
        // arcanas VI, VIII e XXI e taxa inicial (0.3.0)
        internal ConfigEntry<float> StartRate, AstroRadius, AstroRadiusMax, SarabandeHeal, SarabandePerSec;
        internal ConfigEntry<float> GrooveInterval, GrooveDuration, GroovePull;
        internal ConfigEntry<int> AstroExtraFangs;
        internal ConfigEntry<bool> AstroOn, SarabandeOn, GrooveOn, TickDamageOn;
        internal ConfigEntry<float> TickSeconds, TickDamageMul;
        // personagem Astrelion Nox
        internal ConfigEntry<bool> NoxInstall, NoxFangStart, NoxFirstLevel, BreathOn;
        internal ConfigEntry<float> BreathPower, BreathBonus, BreathHueShift;
        internal ConfigEntry<float> NoxStackBonus, NoxRerollStep, NoxPullDuration, NoxPullForce;
        internal ConfigEntry<int> NoxRerollMax;

        public override void Load()
        {
            Instance = this;
            Dir = Path.GetDirectoryName(typeof(StarDragonPlugin).Assembly.Location) ?? ".";

            Enabled = Config.Bind("Geral", "Ligado", true, "Liga/desliga o item (desligado = ele não aparece no level-up).");
            StacksFor60 = Config.Bind("Execucao", "AcumulosPara60b", 3800f, "Acúmulos (abates na área) para a execução chegar a 60%. A curva desacelera: o dobro dá ~84%, o triplo ~94%, e 100% só bem depois. Meta: ~60% aos 30 min.");
            SatOrbit = Config.Bind("Olho", "DentesDistancia", 0.85f, "Distância dos 2 Dentes que orbitam o Olho (fração do raio da área).");
            SatRadius = Config.Bind("Olho", "DentesRaio", 0.35f, "Raio do campo de cada Dente orbitando (fração do raio da área).");
            SatPull = Config.Bind("Olho", "DentesForca", 1.5f, "Força de atração dos Dentes orbitando (vezes a do Olho).");
            SatSpeed = Config.Bind("Olho", "DentesVelocidade", 70f, "Velocidade da órbita dos Dentes (graus por segundo).");
            BossFactor = Config.Bind("Execucao", "FatorChefe", 0.5f, "Chefes usam esta fração da taxa (0,5 = metade).");
            ReaperFactor = Config.Bind("Execucao", "FatorReaper", 0.2f, "O Reaper (e os outros Ceifadores) usam esta fração da taxa (0,2 = 1/5).");
            PullBase = Config.Bind("Atracao", "Base", 0.6f, "Velocidade de atração no nível 1 (unidades do mundo por segundo).");
            PullPerLevel = Config.Bind("Atracao", "PorNivel", 0.25f, "Quanto a atração aumenta a cada nível.");
            PullEvolved = Config.Bind("Atracao", "Evoluido", 1.8f, "Velocidade de atração do Olho do Dragão Estelar.");
            SafeZone = Config.Bind("Atracao", "ZonaSegura", 0.45f,
                "Fração do raio da área em volta do personagem onde a atração para: os inimigos ficam num anel, " +
                "não em cima dele (0 = puxa até o centro, como antes).");
            ArmorOn = Config.Bind("Armadura", "Ligada", true, "A taxa de execução dá Armadura ao personagem (Dente e Olho).");
            ArmorStep = Config.Bind("Armadura", "PorcentagemPorPonto", 15f, "+1 de Armadura a cada X% de taxa de execução.");
            ArmorMax = Config.Bind("Armadura", "Maximo", 6f, "Máximo de Armadura que o item pode dar.");
            AreaBase = Config.Bind("Area", "Base", 1.0f, "Área do nível 1 (1 = área do Alho).");
            AreaPerLevel = Config.Bind("Area", "PorNivel", 0.1f, "Área somada a cada nível.");
            EvoArea = Config.Bind("Area", "Evoluido", 2.0f, "Área do Olho do Dragão Estelar.");
            Rarity = Config.Bind("Geral", "Raridade", 100, "Peso no sorteio do level-up (100 = comum, como a maioria das armas).");
            ShowHud = Config.Bind("Tela", "MostrarContador", true, "Mostra a taxa de execução e os acúmulos na tela durante a partida.");
            TintAura = Config.Bind("Tela", "AuraAzul", true, "Aura estelar animada (arte própria do mod; sem os PNGs, o desenho do Devorador de Almas pintado). Desligado = aura normal do Alho.");

            StartRate = Config.Bind("Execucao", "TaxaInicial", 0.01f, "Taxa de execução (%) logo ao pegar o item, antes de qualquer acúmulo.");
            AstroOn = Config.Bind("Arcanas", "AstronomiaLigada", true, "XXI - Astronomia Sangrenta: o raio cresce com o Magnetismo e a Quantidade põe mais Dentes orbitando o Olho.");
            AstroRadius = Config.Bind("Arcanas", "AstronomiaRaioPor100Magnetismo", 0.25f, "Com a XXI: +X do raio a cada 100 de Magnetismo acima de 30 (0.25 = +25%).");
            AstroRadiusMax = Config.Bind("Arcanas", "AstronomiaRaioMax", 0.6f, "Com a XXI: aumento máximo do raio pelo Magnetismo (0.6 = +60%).");
            AstroExtraFangs = Config.Bind("Arcanas", "AstronomiaDentesExtras", 2, "Com a XXI: máximo de Dentes extras no Olho (1 por ponto de Quantidade).");
            SarabandeOn = Config.Bind("Arcanas", "SarabandaLigada", true, "VI - Sarabanda da Cura: cada execução cura (a carta dobra a cura e fere quem estiver perto).");
            SarabandeHeal = Config.Bind("Arcanas", "SarabandaCura", 1f, "Com a VI: PV curados por execução (antes de a carta dobrar).");
            SarabandePerSec = Config.Bind("Arcanas", "SarabandaCurasPorSegundo", 5f, "Com a VI: máximo de curas por segundo.");
            GrooveOn = Config.Bind("Arcanas", "MadGrooveLigada", true, "VIII - Mad Groove: pulso gravitacional que traz os inimigos da tela até o anel.");
            GrooveInterval = Config.Bind("Arcanas", "MadGrooveIntervalo", 120f, "Com a VIII: segundos entre um pulso e outro.");
            GrooveDuration = Config.Bind("Arcanas", "MadGrooveDuracao", 2f, "Com a VIII: duração do pulso, em segundos.");
            GroovePull = Config.Bind("Arcanas", "MadGrooveForca", 6f, "Com a VIII: velocidade do puxão durante o pulso.");
            BloodlineHp = Config.Bind("Arcanas", "LinhagemDivinaVida", true, "Com a arcana IX - Linhagem Divina, cada execução dá +0,5 de Vida Máx (como os abates por retaliação da carta). O acúmulo mais rápido com vida baixa vale sempre que a carta estiver ativa.");
            TickDamageOn = Config.Bind("Dano", "Ligado", true, "Inimigos dentro da área perdem, a cada tique, a % de execução atual da vida MÁXIMA deles (0,01% de 100 de vida = 0,01 por segundo).");
            TickSeconds = Config.Bind("Dano", "Tique", 1f, "Segundos entre um tique de dano e outro.");
            TickDamageMul = Config.Bind("Dano", "Multiplicador", 1f, "Multiplica o dano por tique (1 = exatamente a % de execução por segundo).");
            NoxInstall = Config.Bind("Personagem", "InstalarAstrelionNox", true, "Copia o Astrelion Nox para a pasta de personagens personalizados do jogo (AppData\\LocalLow\\poncle\\Vampire Survivors\\CustomCharacters).");
            NoxFangStart = Config.Bind("Personagem", "ComecaComDente", true, "O Astrelion Nox começa com o Dente de Dragão Estelar.");
            NoxFirstLevel = Config.Bind("Personagem", "NivelDeGraca", true, "O Astrelion Nox ganha 1 nível logo no começo da partida, para escolher uma arma de dano.");
            BreathOn = Config.Bind("Personagem", "SoproEstelar", true, "O Astrelion Nox tem uma bola de fogo azul escondida (Varinha de Fogo com 1 só bola).");
            BreathPower = Config.Bind("Personagem", "SoproPoder", 2f, "Poder da bola de fogo (a Varinha de Fogo começa com 2 = 20 de dano).");
            BreathBonus = Config.Bind("Personagem", "SoproBonusExecucao", 1f, "Dano extra por acerto = vida máxima do alvo × % de execução × este valor (0 desliga).");
            BreathHueShift = Config.Bind("Personagem", "SoproCor", 190f, "Quanto girar a cor da bola de fogo, em graus (190 = laranja vira azul; 240 = roxo).");
            NoxStackBonus = Config.Bind("Personagem", "AcumulosMaisRapidos", 0.25f, "Quanto os acúmulos do Astrelion Nox crescem a mais (0,25 = 25%).");
            NoxRerollStep = Config.Bind("Personagem", "RerrolagemACada", 20f, "+1 de Rerrolagem a cada X% de execução.");
            NoxRerollMax = Config.Bind("Personagem", "RerrolagemMaxima", 4, "Máximo de Rerrolagem ganha pela execução (além da 1 inicial).");
            NoxPullDuration = Config.Bind("Personagem", "PentagramaDuracao", 1.5f, "Com o Pentagrama: duração do puxão do mapa, em segundos.");
            NoxPullForce = Config.Bind("Personagem", "PentagramaForca", 14f, "Com o Pentagrama: velocidade do puxão do mapa (chefes e Ceifadores ficam de fora).");
            Injector.Log = Log;
            Mechanics.Log = Log;
            Injector.LoadSprites(Dir);
            Art.Load(Dir);

            var h = new Harmony(Guid);
            try
            {
                var m = AccessTools.Method(typeof(VampireSurvivors.Data.DataManager), "BuildConvertedData");
                if (m != null) h.Patch(m, postfix: new HarmonyMethod(typeof(Injector), nameof(Injector.AfterBuildConvertedData)));
                else Log.LogWarning("DataManager.BuildConvertedData não encontrado — vou injetar pela leitura periódica.");
            }
            catch (Exception e) { Log.LogWarning("Gancho dos dados falhou (vou injetar pela leitura periódica): " + e.Message); }

            Evo.Install(h);
            Nox.Hook(h);
            global::StarDragon.Breath.Hook(h);
            Nox.Install(Dir);
            AddComponent<StarDragonHost>();
            Log.LogInfo($"Dente de Dragão Estelar {Version} carregado (ids {(int)Fang}/{(int)Eye}).");
        }
    }

    /// <summary>Componente minimo no IL2CPP: so repassa Update/OnGUI para a logica (classes C# comuns).</summary>
    public sealed class StarDragonHost : MonoBehaviour
    {
        public StarDragonHost(IntPtr ptr) : base(ptr) { }
        void Update() { Mechanics.Update(); }
        void OnGUI() { Mechanics.OnGUI(); }
    }
}
