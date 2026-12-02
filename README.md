# Tidekeeper

Fishing that is worth doing. The game's own rod, baits and fish, with a real fight on the line, bites you can feel, a rod that grows with you, a log of every fish you know and a dish for every biome.

Every module can be switched off on its own.

## What it does

### The fight
- A hooked fish fights back. Hold **block** to reel in. When the fish surges, ease off or the line takes the strain. Don't leave the line slack, or the fish swims free.
- The line wears with every mistake. You can't see the wear, but you hear and feel a few fibres snap before it goes.
- Fish shake their heads, rush at you and surge. Your body trembles with the pull, and the bar shakes with it.
- At 2 m the fish hangs from the rod: **Use** keeps it, **Hide** lets it go.

### The cast
- A slower cast with a bar that shows how far it goes, and a marker where the float will land.
- Reeling an empty line brings the float back slowly over the water.

### Bites you feel, not read
- No text alerts. When a fish nibbles and can be hooked, you hear a small *plip* and feel a tug of the rod.
- A soft low tone means a fish ignored your bait.
- Bubbles rise from the float when it lands near fish that take your bait (one per fish, up to three).

### Bait
- No need to equip a bait. A fish bites if its bait is in your bag or your **Bait Pouch**, and only that bait is used up when you hook it. Casting still needs at least one bait.
- **Bait Pouch** (workbench: 4 leather scraps, 2 deer hide): holds your baits.

### The rods
- **Primitive Fishing Rod** (workbench: 4 wood, 2 resin, 2 leather scraps): for day one. Shorter cast, a weaker line, basic bait only, so it catches the Meadows' fish.
- **Haldor's rod** starts with the fish of the Meadows and the Black Forest. Rod parts open the rest.
- A fish above what your rod can hold wears the line through, whatever you do.

### Rod parts and the Rod Stand
- **Rod Stand** (hammer, Misc tab, near a workbench: 6 wood, 2 resin). Press **E** on it to fit parts to Haldor's rod. The rod stands in it while the window is open.
- Four parts, made at the forge in five metals (Bronze, Iron, Silver, Black Metal, Eitr), each with a material from the same biome:
  - **Fishing Line:** which fish the rod can hold, and how strong the line is.
  - **Reel:** the line comes in faster.
  - **Rod Grip:** a surge frays the line less and takes less of it.
  - **Fish Hook:** more time to set the hook after a nibble.
- A part's recipe opens once every fish below its tier is in your log (Bronze: the Meadows and the Black Forest; Iron: also the Swamp and the Mountain caves...).
- Hugin the raven explains it the first time you hold a fishing rod and the first time you build a Rod Stand.
- The parts are kept inside the rod, so they go with it to any chest, world or server. The rod shows them: each part takes on its metal's colour, and so do the line and the float when you cast. Eitr line glows.

### Ægir's Log
- Press **I** to open your fishing log. If Recipe Book or Wavekeeper use the same key, a wheel opens instead to pick one. With only Tidekeeper, I opens the log straight away.
- For each fish: whether you have seen it, the bait it likes, how many you caught, kept, released and lost, and the longest and heaviest one.
- Every fish you lift out gets a length and a weight, pushed up by its level, written into the fish when you keep it.
- The log is saved on your character, so it goes with you to any world or server.
- **World records.** Each fish's page shows the top 10 anglers of this world: the heaviest one each of them landed, with its length. Your row is highlighted. Anglers with the mod who meet pass their records to each other, so the list fills up by word of mouth. On a new world it starts with the best fish in your log.

### A dish for every biome
Each dish is made in the cauldron with that biome's fish. Its recipe opens the first time you catch one of its fish. The bonus lasts as long as the food.

| Dish | Fish | Bonus |
|---|---|---|
| Perch Skewer | Perch | Stamina comes back 50% faster |
| Pike Herb Roast | Pike | Health comes back twice as fast |
| Trollfish Mushroom Stew | Trollfish | Mining and chopping cost 20% less stamina |
| Smoked Herring | Giant Herring | Poison resistance |
| Tetra Broth | Tetra | Frost resistance |
| Grouper Flatbread | Grouper | Running and jumping cost 25% less stamina |
| Sailor's Chowder | Tuna | Fishing XP +25%, and your ship sails 33% faster while you steer |
| Coral Cod Pot | Coral Cod | Swimming costs half the stamina and is 50% faster |
| Angler Fillet | Anglerfish | The wisp lights the mist 50% farther |
| Ember-grilled Magmafish | Magmafish | Fire resistance |
| Puffer Sap Glaze | Pufferfish | Half the fall damage, and you jump 60% higher |

## Requirements

- [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/)
- It adds items and a building piece, so every player on a server should have it. The server itself doesn't need it.
- Works with **Vikings Archer**: its bow abilities leave the fishing rod alone, so holding block reels the line.

## Installation

**r2modman / Thunderstore Mod Manager:** click *Install*. To install a downloaded zip: Settings → *Import local mod*.

**Manual:**
1. Extract the zip.
2. Copy the `plugins/Tidekeeper` folder into `Valheim/BepInEx/plugins/`.
   Result: `Valheim/BepInEx/plugins/Tidekeeper/Tidekeeper.dll`.
3. Launch the game.

To update, delete the old `Tidekeeper` folder before copying the new one.

## Settings (`BepInEx/config/felih.Tidekeeper.cfg`)

Press **F1** in game (requires Configuration Manager) or edit the file.

| Setting | Default | What it does |
|---|---|---|
| LineTension | true | The fight on the line |
| Sounds | true | Reel clicks and the fish thrashing during a fight |
| CastBar | true | The slower cast with its bar and landing marker |
| BiteAlerts | true | The plip, the tug, the low tone and the bubbles |
| Volume | 1 | Volume of those sounds (0 to 2) |
| AutomaticBait | true | Fish bite if their bait is in your bag or pouch |
| PrimitiveRod | true | The Primitive Fishing Rod (restart after changing) |
| RodParts | true | Rod parts and the Rod Stand (restart after changing) |
| Key | I | Opens Ægir's Log |
| Scale | 1 | Size of the log window (0.6 to 2) |
| BiomeDishes | true | The biome dishes (restart after changing) |
| ResetLog | false | Wipes your character's fishing log the next time it loads, then turns itself off |
| DetailedLog | false | Writes what each cast and fight does to the BepInEx log (for bug reports) |

---

# Tidekeeper (Português)

Pescar passa a valer a pena. A vara, as iscas e os peixes do próprio jogo, com uma luta de verdade na linha, mordidas que você sente, uma vara que evolui com você, um registro de todo peixe que você conhece e um prato para cada bioma.

Cada parte pode ser desligada separadamente.

## O que faz

### A luta
- O peixe fisgado briga. Segure **bloquear** para recolher a linha. Quando o peixe dá uma arrancada, solte, senão a linha sofre. Não deixe a linha frouxa, senão o peixe escapa.
- A linha se desgasta a cada erro. Você não vê o desgaste, mas ouve e sente algumas fibras arrebentando antes dela partir.
- Os peixes sacodem a cabeça, correm na sua direção e dão arrancadas. Seu corpo treme com o puxão e a barra treme junto.
- A 2 m o peixe fica pendurado na vara: **Usar** fica com ele, **Esconder** solta.

### O arremesso
- Um arremesso mais lento, com uma barra que mostra até onde vai e uma marca de onde a boia vai cair.
- Recolher a linha vazia traz a boia devagar pela água.

### Mordidas que você sente, não lê
- Nada de aviso em texto. Quando um peixe belisca e dá para fisgar, você ouve um *plip* e sente um puxão na vara.
- Um tom grave e baixo quer dizer que um peixe ignorou sua isca.
- Sobem bolhas da boia quando ela cai perto de peixes que aceitam sua isca (uma por peixe, até três).

### Isca
- Não precisa equipar isca. O peixe morde se a isca dele está na sua bolsa ou na **Bait Pouch**, e só essa isca é gasta quando ele é fisgado. Para arremessar ainda precisa ter pelo menos uma isca.
- **Bait Pouch** (bancada: 4 retalhos de couro, 2 couros de cervo): guarda suas iscas.

### As varas
- **Primitive Fishing Rod** (bancada: 4 madeiras, 2 resinas, 2 retalhos de couro): para o primeiro dia. Arremesso mais curto, linha mais fraca, só isca básica, então pega os peixes de Meadows.
- **A vara do Haldor** começa com os peixes de Meadows e Black Forest. As peças da vara liberam o resto.
- Um peixe acima do que sua vara aguenta gasta a linha até partir, não importa o que você faça.

### Peças da vara e o Rod Stand
- **Rod Stand** (martelo, aba Misc, perto de uma bancada: 6 madeiras, 2 resinas). Aperte **E** nele para colocar peças na vara do Haldor. A vara fica em pé nele enquanto a janela está aberta.
- Quatro peças, feitas na forja em cinco metais (Bronze, Iron, Silver, Black Metal, Eitr), cada uma com um material do mesmo bioma:
  - **Fishing Line:** quais peixes a vara aguenta e a força da linha.
  - **Reel:** a linha vem mais rápido.
  - **Rod Grip:** a arrancada desgasta menos a linha e leva menos dela.
  - **Fish Hook:** mais tempo para fisgar depois da beliscada.
- A receita de uma peça abre quando todos os peixes abaixo do nível dela estão no seu registro (Bronze: Meadows e Black Forest; Iron: também Swamp e as cavernas da Mountain...).
- O corvo Hugin explica isso na primeira vez que você pega uma vara de pesca e na primeira vez que constrói um Rod Stand.
- As peças ficam guardadas dentro da vara, então vão com ela para qualquer baú, mundo ou servidor. A vara mostra as peças: cada uma fica com a cor do seu metal, e a linha e a boia também ao arremessar. A linha de Eitr brilha.

### Ægir's Log
- Aperte **I** para abrir seu registro de pesca. Se o Recipe Book ou o Wavekeeper usam a mesma tecla, abre uma roda para escolher. Só com o Tidekeeper, o I abre o registro direto.
- Para cada peixe: se você já viu, a isca que ele gosta, quantos você pegou, guardou, soltou e perdeu, e o maior e o mais pesado.
- Todo peixe que você tira da água ganha comprimento e peso, maiores conforme o nível dele, gravados no peixe quando você fica com ele.
- O registro fica salvo no seu personagem, então vai com você para qualquer mundo ou servidor.
- **Recordes do mundo.** A página de cada peixe mostra os 10 melhores pescadores deste mundo: o mais pesado que cada um pegou, com o comprimento. A sua linha fica destacada. Pescadores com o mod que se encontram passam os recordes um pro outro, e a lista vai enchendo no boca a boca. Num mundo novo ela começa com os melhores peixes do seu registro.

### Um prato para cada bioma
Cada prato é feito no caldeirão com o peixe do bioma. A receita abre na primeira vez que você pega um dos peixes dela. O bônus dura enquanto a comida durar.

| Prato | Peixe | Bônus |
|---|---|---|
| Perch Skewer | Perch | Stamina volta 50% mais rápido |
| Pike Herb Roast | Pike | Vida volta duas vezes mais rápido |
| Trollfish Mushroom Stew | Trollfish | Minerar e cortar gastam 20% menos stamina |
| Smoked Herring | Giant Herring | Resistência a veneno |
| Tetra Broth | Tetra | Resistência a frio |
| Grouper Flatbread | Grouper | Correr e pular gastam 25% menos stamina |
| Sailor's Chowder | Tuna | XP de pesca +25%, e seu barco anda 33% mais rápido enquanto você pilota |
| Coral Cod Pot | Coral Cod | Nadar gasta metade da stamina e é 50% mais rápido |
| Angler Fillet | Anglerfish | O wisp ilumina a névoa 50% mais longe |
| Ember-grilled Magmafish | Magmafish | Resistência a fogo |
| Puffer Sap Glaze | Pufferfish | Metade do dano de queda, e você pula 60% mais alto |

## Requisitos

- [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/)
- O mod adiciona itens e uma construção, então todos os jogadores de um servidor devem ter. O servidor em si não precisa.
- Funciona com o **Vikings Archer**: as habilidades de arco dele deixam a vara de pesca em paz, então segurar bloquear recolhe a linha.

## Instalação

**r2modman / Thunderstore Mod Manager:** clique em *Install*. Para instalar um zip baixado: Settings → *Import local mod*.

**Manual:**
1. Extraia o zip.
2. Copie a pasta `plugins/Tidekeeper` para `Valheim/BepInEx/plugins/`.
   Resultado: `Valheim/BepInEx/plugins/Tidekeeper/Tidekeeper.dll`.
3. Abra o jogo.

Para atualizar, apague a pasta `Tidekeeper` antiga antes de copiar a nova.

## Configuração

Aperte **F1** no jogo (precisa do Configuration Manager) ou edite `BepInEx/config/felih.Tidekeeper.cfg`. As opções estão na tabela em inglês acima.
