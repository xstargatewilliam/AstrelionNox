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
    /// X cresce com cada inimigo morto dentro da área. Nível 8 + Coração do Ninho = Olho do Dragão Estelar (acumula em dobro).
    /// </summary>
    [BepInPlugin(Guid, "StarDragon", Version)]
    public sealed class StarDragonPlugin : BasePlugin
    {
        public const string Guid = "abaddon.stardragon";
        public const string Version = "1.1.5";

        /// <summary>Ids novos (fora da lista do jogo). Numeros altos para nao colidir com armas futuras.</summary>
        public static readonly WeaponType Fang = (WeaponType)77001;
        public static readonly WeaponType Eye = (WeaponType)77002;
        public static readonly WeaponType Breath = (WeaponType)77003; // Sopro Estelar (Astrelion Nox)
        public static readonly WeaponType Heart = (WeaponType)77004;  // Coração do Ninho (item passivo, catalisador do Olho)

        internal static StarDragonPlugin Instance;
        internal string Dir;

        // opções públicas (BepInEx\config\abaddon.stardragon.cfg)
        internal ConfigEntry<bool> Enabled, ShowHud, TintAura, ArmorOn, TickDamageOn, SoundOn, BlueNumbersOn;
        internal ConfigEntry<float> SoundVolume;
        internal ConfigEntry<bool> BloodlineHp, AstroOn, SarabandeOn, GrooveOn;
        internal ConfigEntry<bool> NoxInstall, NoxFirstLevel, BreathOn, NoxPullOn, NestOn;
        internal ConfigEntry<float> NestEggInterval, NestHatchTime, NestDuration, NestPupDamage, NestPupSpeed, NestPupPull;
        internal ConfigEntry<int> NestLimit;
        internal ConfigEntry<string> CfgVersion;
        internal ConfigEntry<int> Rarity;
        internal ConfigEntry<float> StacksFor60, ArmorStep, ArmorMax, TickDamageMul;

        // valores de equilíbrio fixos (não aparecem no arquivo de configuração)
        internal readonly Val<float> SatOrbit = 0.85f, SatRadius = 0.35f, SatPull = 1.5f, SatSpeed = 70f;
        internal readonly Val<float> BossFactor = 0.5f, ReaperFactor = 0.2f;
        internal readonly Val<float> PullBase = 0.6f, PullPerLevel = 0.25f, PullEvolved = 1.8f, SafeZone = 0.45f;
        internal readonly Val<float> AreaBase = 1.0f, AreaPerLevel = 0.1f, EvoArea = 2.0f;
        internal readonly Val<float> StartRate = 0.01f, AstroRadius = 0.25f, AstroRadiusMax = 0.6f;
        internal readonly Val<float> SarabandeHeal = 1f, SarabandePerSec = 5f;
        internal readonly Val<float> GrooveInterval = 120f, GrooveDuration = 2f, GroovePull = 6f;
        internal readonly Val<int> AstroExtraFangs = 2;
        internal readonly Val<float> TickSeconds = 1f;
        internal readonly Val<bool> NoxFangStart = true;
        internal readonly Val<float> BreathPower = 2f, BreathBonus = 1f, BreathScale = 1f, BreathHueShift = 190f;
        internal readonly Val<float> BossTickCap = 0.01f; // chefes perdem no máximo 1% da vida máxima por segundo no dano por tique
        internal readonly Val<float> NoxStackBonus = 0.25f, NoxRerollStep = 20f, NoxPullDuration = 1.5f, NoxPullForce = 14f;
        internal readonly Val<int> NoxRerollMax = 4;
        // 2.0: dano por segundo separado da execução, teto da execução e limites
        internal readonly Val<float> TickBase = 0.01f, TickPerLevel = 0.0025f, TickEye = 0.03f; // % da vida máxima por segundo
        internal readonly Val<float> RateCap = 0.95f;          // a execução para em 95%
        internal readonly Val<int> BreathMaxAmount = 2;        // Sopro: no máximo 2 estrelas por disparo, com qualquer Quantidade
        internal readonly Val<int> BloodlineMaxExecs = 100;    // IX: Vida Máx só pelas 100 primeiras execuções da partida (+50)
        // Coração do Ninho: efeitos no Astrelion, por nível (somam)
        internal readonly Val<float> HeartStay = 0.10f, HeartPull = 0.10f, HeartDamage = 0.10f, HeartHatch = 0.10f;
        // Coração do Ninho: bônus para qualquer personagem, por nível (Área e Duração)
        internal readonly Val<float> HeartArea = 0.04f, HeartDuration = 0.04f;

        public override void Load()
        {
            Instance = this;
            Dir = Path.GetDirectoryName(typeof(StarDragonPlugin).Assembly.Location) ?? ".";

            // Geral / General
            Enabled = Config.Bind("Geral", "Ligado", true,
                "Liga ou desliga o Dente de Dragão Estelar (desligado, ele não aparece no level-up).\n" +
                "Turns the Star Dragon Fang on or off (when off, it never shows up on level-up).");
            Rarity = Config.Bind("Geral", "Raridade", 100,
                "Chance de o Dente aparecer no level-up (100 = comum, como a maioria das armas).\n" +
                "How often the Fang shows up on level-up (100 = common, like most weapons).");
            ShowHud = Config.Bind("Geral", "MostrarTaxaNaTela", true,
                "Mostra o painel do Dragão Estelar abaixo do ouro: execução, ninho, armadura e rerrolagens.\n" +
                "Shows the Star Dragon panel below the gold counter: execution, nest, armor and rerolls.");
            TintAura = Config.Bind("Geral", "AuraEstelar", true,
                "Aura estelar animada em volta do personagem. Desligado, usa a aura simples do Alho.\n" +
                "Animated starry aura around the character. When off, the plain Garlic aura is used.");

            BlueNumbersOn = Config.Bind("Geral", "NumerosAzuis", true,
                "Números de dano da execução (golpe e dano por segundo do campo) em azul.\n" +
                "Execution damage numbers (the execution hit and the field's damage per second) in blue.");

            // Som / Sound
            SoundOn = Config.Bind("Som", "Ligado", true,
                "Sons do mod: disparo e acerto do Sopro Estelar, execução do Dente e do Olho, e ovo, filhote e partida do ninho.\n" +
                "Mod sounds: Star Breath shot and hit, Fang and Eye executions, and the nest's egg, hatchling and farewell.");
            SoundVolume = Config.Bind("Som", "Volume", 0.7f,
                "Volume dos sons do mod (0 a 1), além do volume de efeitos do jogo.\n" +
                "Volume of the mod's sounds (0 to 1), on top of the game's effects volume.");

            // Execução / Execution
            StacksFor60 = Config.Bind("Execucao", "AcumulosPara60", 3800f,
                "Quantos abates dentro da área levam a execução a 60%. Menos = cresce mais rápido. A execução para em 95%.\n" +
                "How many kills inside the area take the execution to 60%. Lower = grows faster. The execution stops at 95%.");

            // Dano / Damage
            TickDamageOn = Config.Bind("Dano", "Ligado", true,
                "A cada segundo, inimigos na área perdem 1% da vida máxima, +0,25% por nível do Dente (3% no Olho). Chefes perdem a metade, no máximo 1% por segundo, e o Ceifador não é afetado.\n" +
                "Every second, enemies inside the area lose 1% of their max health, +0.25% per Fang level (3% with the Eye). Bosses lose half, at most 1% per second, and the Reaper is not affected.");
            TickDamageMul = Config.Bind("Dano", "Multiplicador", 1f,
                "Multiplica esse dano por segundo (1 = os valores acima).\n" +
                "Multiplies that damage per second (1 = the values above).");

            // Armadura / Armor
            ArmorOn = Config.Bind("Armadura", "Ligada", true,
                "A execução dá Armadura ao personagem.\n" +
                "The execution rate grants Armor to the character.");
            ArmorStep = Config.Bind("Armadura", "PorcentagemPorPonto", 15f,
                "+1 de Armadura a cada X% de execução.\n" +
                "+1 Armor for every X% of execution.");
            ArmorMax = Config.Bind("Armadura", "Maximo", 6f,
                "Máximo de Armadura que o item pode dar.\n" +
                "Maximum Armor the item can grant.");

            // Arcanas
            BloodlineHp = Config.Bind("Arcanas", "IX_LinhagemDivina", true,
                "IX: cada execução dá +0,5 de Vida Máx, até +50 por partida.\n" +
                "IX: every execution grants +0.5 Max Health, up to +50 per run.");
            AstroOn = Config.Bind("Arcanas", "XXI_AstronomiaSangrenta", true,
                "XXI: a área cresce com o Magnetismo e a Quantidade põe mais Dentes orbitando o Olho.\n" +
                "XXI: the area grows with Magnet, and Amount adds more Fangs orbiting the Eye.");
            SarabandeOn = Config.Bind("Arcanas", "VI_SarabandaDaCura", true,
                "VI: cada execução cura 1 PV.\n" +
                "VI: every execution heals 1 HP.");
            GrooveOn = Config.Bind("Arcanas", "VIII_MadGroove", true,
                "VIII: a cada 2 minutos, um pulso gravitacional puxa os inimigos de fora da área.\n" +
                "VIII: every 2 minutes, a gravity pulse pulls in the enemies outside the area.");

            // Astrelion Nox
            NoxInstall = Config.Bind("AstrelionNox", "Instalar", true,
                "Coloca o Astrelion Nox na seleção de personagens.\n" +
                "Adds Astrelion Nox to the character selection.");
            NoxFirstLevel = Config.Bind("AstrelionNox", "NivelDeGraca", true,
                "Ganha 1 nível logo no começo da partida.\n" +
                "Gains 1 level right at the start of the run.");
            BreathOn = Config.Bind("AstrelionNox", "SoproEstelar", true,
                "Estrela cadente escondida que vai no inimigo mais perto. O dano dela é multiplicado por (1 + execução): com 15% de execução, 1,15 vez. A Quantidade dá no máximo 1 estrela a mais.\n" +
                "Hidden shooting star that flies at the nearest enemy. Its damage is multiplied by (1 + execution): at 15% execution, 1.15 times. Amount adds at most 1 extra star.");
            NoxPullOn = Config.Bind("AstrelionNox", "PuxaoDoPentagrama", true,
                "Com o Pentagrama, cada disparo puxa os inimigos do mapa inteiro. Só vale com uma das duas armas evoluída: o Olho do Dragão Estelar ou a Lua Deslumbrante.\n" +
                "With the Pentagram, every cast pulls in the enemies of the whole map. Only works once either weapon is evolved: the Star Dragon Eye or Gorgeous Moon.");
            NestOn = Config.Bind("AstrelionNox", "Ninho", true,
                "Instinto Estelar: bota ovos que chocam filhotes dormindo, com o mesmo campo do Dente. Eles puxam gemas e moedas e mandam direto para você.\n" +
                "Star Instinct: lays eggs that hatch into sleeping hatchlings with the same field as the Fang. They pull in gems and coins and send them straight to you.");
            NestEggInterval = Config.Bind("AstrelionNox", "IntervaloOvos", 30f,
                "Segundos entre um ovo e outro enquanto o ninho enche (o primeiro cai aos 20 segundos de partida).\n" +
                "Seconds between eggs while the nest fills up (the first one is laid 20 seconds into the run).");
            NestHatchTime = Config.Bind("AstrelionNox", "TempoChocar", 20f,
                "Segundos para um ovo chocar.\n" +
                "Seconds for an egg to hatch.");
            NestDuration = Config.Bind("AstrelionNox", "DuracaoNinho", 120f,
                "Com o ninho cheio, segundos até os filhotes acordarem e irem embora. Na reta final ele já bota a próxima ninhada, que choca quando eles saem.\n" +
                "With a full nest, seconds until the hatchlings wake up and leave. Near the end he lays the next clutch, which hatches as they leave.");
            NestPupDamage = Config.Bind("AstrelionNox", "DanoFilhotes", 5f,
                "Dano mínimo por segundo no campo dos filhotes, +1 por nível do Dente (o Olho conta como nível 10). Vale o maior entre esse e a % de execução.\n" +
                "Minimum damage per second in the hatchlings' fields, +1 per Fang level (the Eye counts as level 10). The higher of this and the execution % applies.");
            NestPupSpeed = Config.Bind("AstrelionNox", "VelocidadeFilhotes", 1.1f,
                "Os filhotes voam dormindo atrás do Astrelion na velocidade dos inimigos vezes este valor (1,1 = 10% mais rápido; 0 = ficam parados).\n" +
                "Hatchlings fly after Astrelion while asleep at the enemies' speed times this value (1.1 = 10% faster; 0 = they stay put).");
            NestPupPull = Config.Bind("AstrelionNox", "ForcaFilhotes", 2.5f,
                "Força da atração dos filhotes em relação à do Astrelion (2,5 = duas vezes e meia). Os inimigos correm na direção do jogador, então longe dele precisam de mais força.\n" +
                "Hatchlings' pull strength compared to Astrelion's (2.5 = two and a half times). Enemies run toward the player, so away from him they need a stronger pull.");
            NestLimit = Config.Bind("AstrelionNox", "LimiteFilhotes", 2,
                "Quantos filhotes cabem no mapa (+1 com o Olho do Dragão Estelar e +1 com o Coração do Ninho no nível 5, até 4).\n" +
                "How many hatchlings fit on the map (+1 with the Star Dragon Eye and +1 with Nest Heart at level 5, up to 4).");
            CfgVersion = Config.Bind("Interno", "VersaoDoArquivo", "",
                "Não mexa: o mod usa esta linha para atualizar este arquivo quando sai uma versão nova.\n" +
                "Do not change: the mod uses this line to update this file when a new version comes out.");
            UpgradeConfig();

            Injector.Log = Log;
            Mechanics.Log = Log;
            Injector.LoadSprites(Dir);
            Art.Load(Dir);
            Nest.Load(Dir);
            global::StarDragon.Breath.Load(Dir);
            Sfx.Load(Dir);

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
            Sfx.Hook(h);
            BlueNumbers.Hook(h);
            Nox.Install(Dir);
            AddComponent<StarDragonHost>();
            Log.LogInfo($"StarDragon {Version} carregado.");
        }

        /// <summary>
        /// Arquivo de opções de uma versão anterior: reescreve com os textos atuais (as escolhas do jogador ficam)
        /// e troca os tempos do ninho pelos atuais só se ainda estiverem nos padrões antigos (90 / 30 / 90 s).
        /// Assim quem atualiza não precisa apagar o arquivo.
        /// </summary>
        void UpgradeConfig()
        {
            try
            {
                string was = CfgVersion.Value ?? "";
                if (was == Version) return;
                bool oldNest = Mathf.Approximately(NestEggInterval.Value, 90f) && Mathf.Approximately(NestHatchTime.Value, 30f)
                    && Mathf.Approximately(NestDuration.Value, 90f);
                if (oldNest)
                {
                    NestEggInterval.Value = (float)NestEggInterval.DefaultValue;
                    NestHatchTime.Value = (float)NestHatchTime.DefaultValue;
                    NestDuration.Value = (float)NestDuration.DefaultValue;
                }
                CfgVersion.Value = Version;
                Config.Save();
                if (was != "" || oldNest)
                    Log.LogInfo($"Opções atualizadas para a {Version}" + (oldNest ? " (tempos do ninho trocados pelos atuais)." : "."));
            }
            catch (Exception e) { Log.LogWarning("Atualizar o arquivo de opções: " + e.Message); }
        }
    }

    /// <summary>Componente minimo no IL2CPP: so repassa Update/OnGUI para a logica (classes C# comuns).</summary>
    public sealed class StarDragonHost : MonoBehaviour
    {
        public StarDragonHost(IntPtr ptr) : base(ptr) { }
        void Update() { Mechanics.Update(); }
    }

    /// <summary>Valor fixo com a mesma forma de uma opção (.Value), para o código não depender de onde ele vem.</summary>
    internal sealed class Val<T>
    {
        public readonly T Value;
        Val(T v) { Value = v; }
        public static implicit operator Val<T>(T v) => new Val<T>(v);
    }
}
