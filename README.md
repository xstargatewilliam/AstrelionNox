![Astrelion Nox](art/nexus/header.jpg)

# Astrelion Nox — Dente de Dragão Estelar

Mod para **Vampire Survivors** que adiciona uma arma nova, o **Dente de Dragão Estelar**, sua evolução, o **Olho do Dragão Estelar**, um item passivo, o **Coração do Ninho**, e um personagem novo, o dragão **Astrelion Nox**, com o seu ninho de filhotes.

Por **Abaddon Blackstar**. *English below.*

## ⬇️ Baixar / Download

**[Baixe a versão mais recente em Releases](https://github.com/xstargatewilliam/AstrelionNox/releases/latest)**: o arquivo `AstrelionNox-x.y.z.zip`, em **Assets**. O botão verde *Code → Download ZIP* baixa só o código-fonte, não o mod pronto.

**[Download the latest version from Releases](https://github.com/xstargatewilliam/AstrelionNox/releases/latest)**: the `AstrelionNox-x.y.z.zip` file under **Assets**. The green *Code → Download ZIP* button only gets the source code, not the ready-to-use mod.

## Dente de Dragão Estelar

Uma arma diferente das outras: ela não mata sozinha, ela prepara o terreno.

- Cria uma área em volta do personagem que **puxa os inimigos** até um anel à sua volta, sem jogá-los em cima dele.
- **Executa** na hora qualquer inimigo dentro da área que esteja abaixo de uma % da vida máxima.
- Essa % (a **execução**) começa em 0,01% e cresce a cada inimigo que morre dentro da área, por qualquer arma: cerca de 60% depois de 3.800 abates, 84% no dobro e 94% no triplo. Ela para em **95%**.
- **Dano por segundo**, separado da execução: os inimigos na área perdem 1% da vida máxima por segundo, +0,25% por nível do Dente (3% no Olho). Chefes perdem a metade, no máximo 1% por segundo, e o Ceifador não é afetado.
- **Armadura:** +1 a cada 15% de execução, até +6.
- Chefes sentem metade do efeito, e o Ceifador, 1/5.
- Um painel abaixo do ouro mostra a execução, a armadura e, no Astrelion, o ninho e as rerrolagens.

Começa fraco de propósito: quanto mais cedo você pega, mais ele acumula.

### Evolução: Olho do Dragão Estelar

![Dente → Olho](art/nexus/evolution.png)

**Dente nível 8 + Coração do Ninho + baú.**

- Área maior e atração mais forte.
- Dois Dentes orbitam o personagem, cada um com seu próprio campo de atração.
- Cada abate vale o dobro para a execução.

### Coração do Ninho

<img src="src/StarDragon.Plugin/assets/coracao_do_ninho.png" width="64">

Item passivo de 5 níveis e o **catalisador do Olho**: com o Dente no nível 8 e o Coração em qualquer nível, o baú traz a evolução.

- Para qualquer personagem: **+4% de Área e +4% de Duração** por nível.
- No Astrelion, cada nível libera um efeito no ninho: **nv 1**, filhotes ficam 10% mais tempo; **nv 2**, puxam 10% mais forte; **nv 3**, campos deles causam 10% mais dano; **nv 4**, ovos chocam 10% mais rápido; **nv 5**, +1 filhote no ninho.

O **Orbímã** continua combinando com o Astrelion: o raio em que os filhotes puxam gemas e moedas cresce com o Magnetismo.

### Arcanas

O Dente e o Olho aparecem nas cartas destas arcanas:

- **IX – Linhagem Divina:** cada execução dá +0,5 de Vida Máx (até +50 por partida), e quanto menor a vida, mais rápido a execução cresce (até 2×).
- **XXI – Astronomia Sangrenta:** a área cresce com o Magnetismo (até +60%), e cada ponto de Quantidade põe mais um Dente orbitando o Olho (até +2).
- **VI – Sarabanda da Cura:** cada execução cura 1 PV (até 5 PV por segundo).
- **VIII – Mad Groove:** a cada 2 minutos, um pulso gravitacional puxa os inimigos de fora da área.

## Astrelion Nox

<p align="center"><img src="art/nexus/nox_walk.gif" width="320"> <img src="art/nexus/nest.gif" width="320"></p>

Um dragão cósmico que nasceu para usar o Dente. Ele aparece na seleção de personagens, já liberado.

- **Atributos:** 70 de Vida Máx, Magnetismo +30%, 1 Rerrolagem.
- **Começa com o Dente de Dragão Estelar** e ganha 1 nível logo no começo da partida, para escolher uma arma.
- **Sopro Estelar:** uma estrela cadente escondida (com o comportamento da Varinha de Fogo), que não ocupa espaço de arma e vai no inimigo mais perto. O dano dela é multiplicado por (1 + execução): com 15% de execução, 1,15 vez. A Quantidade dá no máximo 1 estrela a mais.
- **Predador Estelar:** execução 25% mais rápida e +1 Rerrolagem a cada 20% de execução, até 5 no total.
- **Com o Olho:** em vez dos Dentes-cometa, ovos brilhantes giram em volta dele (só o visual muda).
- **Instinto Estelar (ninho):** ele bota um ovo onde estiver aos 20 segundos e outro a cada 30 segundos até encher o ninho. Cada ovo choca em 20 segundos um filhote dormindo, que voa atrás de você com o mesmo campo do Dente, com atração 2,5× mais forte: puxa, executa e causa dano por segundo (no mínimo 5, +1 por nível do Dente). Cabem 2 filhotes, 3 com o Olho e 4 com o Olho e o Coração do Ninho no nível 5. Abates no campo deles valem 100%, 50%, 25% e 12,5% para a execução. Eles atraem gemas de experiência e moedas num raio de 6× o seu Magnetismo (no mínimo o dobro do campo) e mandam tudo direto para você. Com o ninho cheio, eles ficam 120 segundos; nos últimos 20, ele já bota a próxima ninhada, que choca quando eles vão embora, então quase não fica tempo sem filhotes. No painel, a linha do ninho alterna entre os filhotes ativos, o tempo até o próximo ovo (ou até eles partirem) e os ovos chocando.
- **Com o Pentagrama:** depois que o Dente vira Olho, ou que o Pentagrama vira Lua Deslumbrante, cada disparo puxa os inimigos do mapa inteiro até o anel (chefes ficam de fora).

Personagens personalizados funcionam só no modo local.

## Requisitos

- **Vampire Survivors 1.17** ou mais novo (PC).
- **BepInEx 6 IL2CPP**, build **be.794** ou mais nova. Builds anteriores não abrem o jogo a partir da versão 1.17. Download direto do build 794: [BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794](https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip). Descompacte o conteúdo dentro da pasta do jogo (onde fica o `VampireSurvivors.exe`).

## Instalação

1. Instale o BepInEx 6 IL2CPP na pasta do jogo e abra o jogo uma vez, para ele criar as pastas.
2. Baixe o `AstrelionNox-x.y.z.zip` em [Releases](https://github.com/xstargatewilliam/AstrelionNox/releases/latest), descompacte e copie a pasta `StarDragon` para `Vampire Survivors\BepInEx\plugins\`.
3. Abra o jogo. O Dente aparece no level-up como qualquer arma, e o Astrelion Nox, na seleção de personagens.

Na primeira abertura, o mod copia o Astrelion Nox para a pasta de personagens personalizados do jogo (`%USERPROFILE%\AppData\LocalLow\poncle\Vampire Survivors\CustomCharacters\AstrelionNox`).

**Para desinstalar:** apague `BepInEx\plugins\StarDragon` e a pasta `AstrelionNox` acima. O save continua funcionando normalmente, porque o mod não grava os itens dele na sua coleção.

## Configuração

Depois da primeira abertura, as opções ficam em `BepInEx\config\abaddon.stardragon.cfg`. Ao atualizar o mod, não precisa apagar esse arquivo: o mod atualiza os textos sozinho e mantém as suas escolhas.

| Seção | Opções |
|---|---|
| `Geral` | ligar ou desligar o Dente, raridade no level-up, painel na tela, aura estelar, números azuis |
| `Som` | ligar ou desligar os sons do mod e o volume deles |
| `Execucao` | quantos abates levam a execução a 60% |
| `Dano` | ligar ou desligar o dano por segundo e o multiplicador |
| `Armadura` | ligar ou desligar, % por ponto e máximo |
| `Arcanas` | ligar ou desligar o efeito de cada arcana |
| `AstrelionNox` | instalar o personagem, nível inicial, Sopro Estelar, puxão do Pentagrama e ninho (intervalo dos ovos, tempo para chocar, duração do ninho e limite de filhotes) |

---

## English

A **Vampire Survivors** mod that adds a new weapon, the **Star Dragon Fang**, its evolution, the **Star Dragon Eye**, a passive item, the **Nest Heart**, and a new character, **Astrelion Nox**. The mod is fully translated: in-game texts follow the game's language (Portuguese or English).

**Star Dragon Fang**
- Pulls nearby enemies into a ring around you and **instantly executes** any enemy in the area below a % of its max health.
- The execution % starts at 0.01% and grows with every enemy that dies inside the area, from any weapon (about 60% after 3,800 kills), and stops at 95%.
- Damage per second, separate from the execution: enemies in the area lose 1% of their max health per second, +0.25% per Fang level (3% with the Eye). Bosses lose half, at most 1% per second; the Reaper is not affected.
- +1 Armor for every 15% of execution (up to +6). Bosses take half the effect; the Reaper, 1/5.
- **Evolves** into the **Star Dragon Eye** with the **Nest Heart** at level 8: bigger area, two orbiting Fangs, and kills count double.
- **Arcanas** IX, XXI, VI and VIII have their own bonuses with the Fang (IX gives at most +50 Max Health per run).

**Nest Heart**
- 5-level passive item and the Eye's catalyst. For any character: +4% Area and +4% Duration per level.
- For Astrelion, each level unlocks a nest effect: hatchlings stay 10% longer (1), pull 10% harder (2), their fields deal 10% more damage (3), eggs hatch 10% faster (4), +1 hatchling (5).
- Attractorb still pairs well with Astrelion: the hatchlings' gem and coin radius grows with Magnet.

**Astrelion Nox**
- 70 Max Health, +30% Magnet, 1 Reroll.
- Starts with the Fang, gains 1 level at the start of the run, and has a hidden shooting star (Star Breath, based on the Fire Wand) that flies at the nearest enemy, with its damage multiplied by (1 + execution); Amount adds at most 1 extra star.
- **Star Instinct (nest):** he lays an egg at 20 seconds and another every 30 seconds until the nest is full. Each egg hatches in 20 seconds into a sleeping hatchling that flies after you with the Fang's field and a 2.5× stronger pull: it pulls, executes and deals damage per second (at least 5, +1 per Fang level). Up to 2 hatchlings (3 with the Eye, 4 with the Eye and a level 5 Nest Heart); kills in their fields count 100%, 50%, 25% and 12.5% for the execution. They pull in experience gems and coins within 6× your Magnet (at least twice their field) and send them straight to you. A full nest stays for 120 seconds; in the last 20 he already lays the next clutch, which hatches as they leave, so you are almost never without hatchlings.
- **Star Predator:** execution grows 25% faster and +1 Reroll every 20% of execution (5 in total); and once the Fang becomes the Eye, or the Pentagram becomes Gorgeous Moon, every Pentagram cast pulls in the enemies of the whole map.
- Custom characters are local only.

**Requirements:** Vampire Survivors 1.17+ (PC) and BepInEx 6 IL2CPP build be.794 or newer ([direct download of build 794](https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip); unzip it into the game folder, next to `VampireSurvivors.exe`).

**Install:** download `AstrelionNox-x.y.z.zip` from [Releases](https://github.com/xstargatewilliam/AstrelionNox/releases/latest), unzip it and copy the `StarDragon` folder into `Vampire Survivors\BepInEx\plugins\` and start the game. Options are in `BepInEx\config\abaddon.stardragon.cfg`. When you update the mod there is no need to delete it: the mod refreshes its texts and keeps your choices.

**Uninstall:** delete `BepInEx\plugins\StarDragon` and `%USERPROFILE%\AppData\LocalLow\poncle\Vampire Survivors\CustomCharacters\AstrelionNox`. Your save is not affected.

---

## Para desenvolvedores

Requer o .NET SDK 6 ou mais novo e o jogo com o BepInEx já instalado (as referências vêm de `BepInEx\core` e `BepInEx\interop`).

1. Copie `local.props.example` para `local.props` e ponha a pasta do jogo em `GameDir`.
2. Rode `dotnet build src/StarDragon.Plugin -c Release`.

A compilação copia o mod para `BepInEx\plugins\StarDragon`. Para só compilar, use `-p:CopyToGame=false`.

## Arte

Toda a arte do mod é original: ícones, aura, efeitos, a estrela cadente do Sopro Estelar, o Astrelion Nox e a arte conceitual. Nenhum arquivo do jogo vai junto com o mod. Os desenhos em alta resolução ficam em `art/`.
