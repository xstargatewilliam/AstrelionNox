# StarDragon — Dente de Dragão Estelar

Mod para **Vampire Survivors** (BepInEx 6 IL2CPP) que adiciona uma arma nova: o **Dente de Dragão Estelar**.
Ele evolui para o **Olho do Dragão Estelar**.

by **Abaddon Blackstar**

## O que o item faz

- Não dá atributos e não causa dano direto.
- Cria uma área em volta do personagem que **puxa os inimigos para perto**. Eles param num anel em volta dele
  (`[Atracao] ZonaSegura`), sem serem arrastados para cima do personagem.
- **Executa** os inimigos que estiverem abaixo de X% da vida máxima.
- X cresce com cada inimigo que morre dentro da área, por qualquer arma: 60% em 3.800 acúmulos, ~84% no dobro e ~94% no triplo.
- Chefes sofrem metade do efeito e o Ceifador 1/5.
- **Armadura:** +1 a cada 15% de taxa de execução, até +6 (`[Armadura]` no arquivo de configuração).
- É fraco no começo de propósito: precisa ser pego cedo para acumular.

**Evolução:** Dente nível 8 + **Orbímã** + baú → **Olho do Dragão Estelar**.
- A área fica maior, a atração mais forte e os acúmulos contam em dobro.
- Dois dentes-cometa orbitam o personagem, cada um com um campo próprio.

**Arcana IX – Linhagem Divina:**
- Cada execução dá +0,5 de Vida Máx.
- Quanto menor a vida, mais rápido os acúmulos crescem (até 2×).

Na tela, abaixo do ouro, aparece a taxa de execução atual (no coop, a de cada jogador).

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
