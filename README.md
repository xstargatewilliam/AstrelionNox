# StarDragon — Dente de Dragão Estelar

Mod para **Vampire Survivors** (BepInEx 6 IL2CPP) que adiciona uma arma nova: o **Dente de Dragão Estelar**.
Ele evolui para o **Olho do Dragão Estelar**.

by **Abaddon Blackstar**

## O que o item faz

- Não dá atributos e não causa dano direto.
- Cria uma área em volta do personagem que **puxa os inimigos para perto**. Eles param num anel em volta dele
  (`[Atracao] ZonaSegura`), sem serem arrastados para cima do personagem.
- **Executa** os inimigos que estiverem abaixo de X% da vida máxima. X começa em 0,01% (`[Execucao] TaxaInicial`).
- X cresce com cada inimigo que morre dentro da área, por qualquer arma: 60% em 3.800 acúmulos, ~84% no dobro e ~94% no triplo.
- **Dano:** a cada segundo, cada inimigo na área perde a % de execução atual da vida máxima dele (0,01% de 100 de vida = 0,01 de dano). Ajustável em `[Dano]`.
- Chefes sofrem metade do efeito e o Ceifador 1/5.
- **Armadura:** +1 a cada 15% de taxa de execução, até +6 (`[Armadura]` no arquivo de configuração).
- É fraco no começo de propósito: precisa ser pego cedo para acumular.

**Evolução:** Dente nível 8 + **Orbímã** + baú → **Olho do Dragão Estelar**.
- A área fica maior, a atração mais forte e os acúmulos contam em dobro.
- Dois dentes-cometa orbitam o personagem, cada um com um campo próprio.
- O Olho não tem níveis: vem pronto no nível 1.

**Arcana IX – Linhagem Divina:**
- Cada execução dá +0,5 de Vida Máx.
- Quanto menor a vida, mais rápido os acúmulos crescem (até 2×).

**Arcana XXI – Astronomia Sangrenta:**
- A área cresce com o Magnetismo: +25% a cada 100 de Magnetismo acima de 30, até +60%.
- Olho do Dragão Estelar: +1 dente orbitando a cada ponto de Quantidade (até +2).

**Arcana VI – Sarabanda da Cura:**
- Cada execução cura 1 PV (até 5 PV por segundo).

**Arcana VIII – Groove da Floresta Louca:**
- A cada 2 minutos, um pulso gravitacional de 2 segundos puxa os inimigos de fora da área.

O Dente e o Olho aparecem na lista de armas dessas quatro cartas. Tudo pode ser ajustado ou desligado em `[Arcanas]`.

Na tela, abaixo do ouro, aparece a taxa de execução atual (no coop, a de cada jogador).

## Personagem: Astrelion Nox

![Astrelion Nox](art/astrelion_nox_conceito.png)

Um dragãozinho cósmico, feito com o sistema oficial de personagens personalizados do jogo (versão 1.17 em diante).
O mod copia a pasta dele sozinho para `%USERPROFILE%\AppData\LocalLow\poncle\Vampire Survivors\CustomCharacters\AstrelionNox`
na abertura do jogo. Ele aparece na seleção de personagens, já comprado.

- **Atributos:** 70 de Vida Máx, Armadura 0, Magnetismo +30%, Rerrolagem 1.
- **Começa com o Dente de Dragão Estelar.**
- **Sopro Estelar:** uma bola de fogo azul escondida (Varinha de Fogo com 1 só bola, sem ocupar espaço de arma). Cada acerto dá dano extra igual à % de execução da vida máxima do alvo. Funciona mesmo sem o Dente.
- **Ganha 1 nível logo no começo da partida**, para escolher uma arma de dano (o Dente sozinho não mata).
- **Acúmulos 25% mais rápidos** na execução.
- **+1 de Rerrolagem a cada 20% de execução**, até +4 (5 no total).
- **Com o Pentagrama:** cada disparo puxa os inimigos comuns do mapa inteiro até o anel seguro (chefes e Ceifadores ficam de fora).

Tudo pode ser ajustado em `[Personagem]` no arquivo de configuração. Personagens personalizados são só locais: não funcionam no modo online.

## Instalação

1. Instale o **BepInEx 6 (IL2CPP)** no Vampire Survivors e abra o jogo uma vez, para ele gerar as pastas.
2. Copie a pasta `StarDragon` (com `StarDragon.dll` e os PNGs) para `Vampire Survivors\BepInEx\plugins\`.
3. Abra o jogo. O item aparece no level-up como qualquer arma.

Faça backup do save antes de testar. As configurações ficam em `BepInEx\config\abaddon.stardragon.cfg`.

## Modo de teste

Começa desligado. **Ctrl+F10** liga e desliga.

| Tecla | O que faz |
|---|---|
| F5 | invencível |
| F6 | Dente +1 nível |
| Shift+F6 | +500 acúmulos |
| F7 | dá o Orbímã |
| F11 | baú ao lado do personagem |

## Compilar

Requer o .NET SDK 6 ou mais novo e o jogo com o BepInEx já instalado (as referências vêm de `BepInEx\core` e `BepInEx\interop`).

1. Copie `local.props.example` para `local.props` e ponha a pasta do jogo em `GameDir`.
2. Rode:

   ```
   dotnet build src/StarDragon.Plugin -c Release
   ```

Por padrão a dll e os PNGs são copiados para `BepInEx\plugins\StarDragon`. Para só compilar, use `-p:CopyToGame=false`.

## Arte

Toda a arte é original do mod.
- `art/originais`: os desenhos em alta resolução.
- `src/StarDragon.Plugin/assets`: as versões reduzidas para a grade de pixel art, geradas por `tools/reduzir_arte.py`.

Se algum PNG da área ou dos efeitos faltar, o mod volta ao desenho do Devorador de Almas pintado.

| Arquivo | Uso |
|---|---|
| `dente_dragao_estelar.png`, `olho_dragao_estelar.png` | ícones (16×16, tamanho nativo do jogo) |
| `area_anel.png` | anel da área (128×128) |
| `area_fundo.png` | galáxia de fundo, em cinza, pintada no código (128×128) |
| `olho_moldura.png` | anel dourado do Olho e anel de impacto da execução do Olho (128×128) |
| `cometa.png` | dentes que orbitam o Olho (32×48) |
| `estrela.png`, `estrela_dourada.png`, `estrela_branca.png` | estrela da execução e estrelas do Olho (16×16) |
| `brilho.png` | brilho do impacto (64×64) |
