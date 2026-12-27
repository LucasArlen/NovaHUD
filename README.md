# Nova Pulse

Overlay de desempenho para jogos no Windows 11, feito para conviver com mods: ele **não injeta nada no jogo**. O FPS vem dos eventos que o próprio Windows emite (ETW), e o painel é uma janela transparente por cima da tela.

![Os cinco visuais](docs/visuais.png)

*Imagens com dados simulados.*

## O que ele mostra

- FPS, frametime, 1% low e 0,1% low. Com Frame Generation, também o **FPS base** (os quadros que o jogo desenhou).
- Placa de vídeo e processador: uso, temperatura, consumo, clock e memória.
- Tecnologias em uso, que aparecem e somem conforme você liga e desliga no jogo: RT, DLSS, FG (Frame Generation), RR (Ray Reconstruction), FSR, XeSS.
- Modo Completo: gargalo, latência, núcleo mais usado, ventoinha, power limit e clock da VRAM.
- A causa provável de cada travada (VRAM cheia, disco, outro programa...), no resumo da partida e, se você quiser, também durante o jogo.
- Resumo da partida ao fechar o jogo, com comparação entre sessões.

Há cinco visuais (Cápsula, NVIDIA, AMD, Clássico e Retrô), ajuste livre de posição e tamanho, e perfil por jogo. Dois cliques no número ao lado de uma barra abrem a edição, para digitar o valor exato.

O **limitador de FPS**, geral ou por jogo, também não injeta nada: o Nova Pulse escreve o valor no perfil do driver da NVIDIA (o mesmo limite do NVIDIA App) e o driver segura os quadros. A mudança vale na próxima vez que o jogo abrir.

![Menu](docs/menu.png)

![Sessões](docs/sessoes.png)

## Requisitos

- Windows 10 ou 11 de 64 bits. O .NET Framework 4.8 já vem nele.
- Permissão de administrador, exigida pelo Windows para ler o FPS.
- Placa de vídeo de qualquer marca. O que cada uma mostra:

| | NVIDIA | AMD | Intel |
|---|---|---|---|
| Uso, temperatura, clock e VRAM | sim | sim | sim |
| Consumo em watts | sim | sim | não |
| Limitador de FPS | sim | não | não |

- Temperatura e consumo do processador: AMD Ryzen e Intel, com o [PawnIO](https://pawnio.eu), que é opcional (veja abaixo).

O que a placa ou o driver não informar não aparece no overlay. **AMD e Intel ainda não foram testadas em placas de verdade**: a leitura usa os mesmos dados do Gerenciador de Tarefas e o driver da AMD, e foi conferida numa RTX 5070 e com dados simulados. Se algo sair errado na sua, abra uma issue. Os visuais "NVIDIA" e "AMD" são só estilos e funcionam com qualquer placa.

## Instalar

Baixe o `NovaPulse-Instalador.exe` em [Releases](https://github.com/LucasArlen/NovaHUD/releases) e abra. Ele não tem assinatura digital, então o SmartScreen do Windows pode avisar: **Mais informações → Executar assim mesmo**. Para remover, use **Configurações → Aplicativos → Aplicativos instalados**.

## Como compilar

Não precisa instalar nada: usa o compilador C# que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Para gerar também o instalador, acrescente `-Instalador`.

Depois abra o `NovaPulse.exe`. Para ele abrir com o Windows, ligue **Comportamento → Iniciar com o Windows** no menu; o programa se copia para `C:\Program Files\Nova Pulse`.

### Temperatura e consumo do processador (opcional)

Instale o [PawnIO](https://pawnio.eu), um driver gratuito e de código aberto. O instalador e o menu do Nova Pulse (**O que mostrar**) têm um atalho para o site. Em processadores AMD Ryzen, é só isso: os valores aparecem em até 30 segundos.

Em processadores Intel, baixe também o `IntelMSR.bin` em [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/releases) e coloque em `C:\Program Files\Nova Pulse`.

Se você joga na FACEIT, use o PawnIO 2.1.0 ou mais novo: as versões antigas impediam o anti-cheat de abrir.

Para compilar com a leitura do Ryzen embutida, coloque o `AMDFamily17.bin` (versão 0.2.12) em `src` antes. O instalador da página de Releases já vem com ele.

## Atalhos

| Atalho | Função |
|---|---|
| Ctrl+Alt+F8 | Troca o visual |
| Ctrl+Alt+F9 | Abre o menu |
| Ctrl+Alt+F10 | Mostra ou esconde o overlay |
| Ctrl+Alt+F11 | Troca a posição |

Todos podem ser trocados em **Comportamento → Atalhos do teclado**, inclusive por uma tecla sozinha, como F7. Ela deixa de funcionar nos outros programas enquanto o Nova Pulse estiver aberto.

## Testes

```powershell
powershell -ExecutionPolicy Bypass -File testes\testar.ps1
```

## Aviso

Projeto pessoal, sem vínculo com NVIDIA, AMD ou MSI. As marcas citadas pertencem aos seus donos.

## Licença

[MIT](LICENSE). O instalador leva o módulo `AMDFamily17.bin`, do projeto [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/tree/0.2.12), sem mudanças e sob a [LGPL-2.1](src/PawnIO.Modules.txt).
