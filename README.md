# NovaHud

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

O **limitador de FPS**, geral ou por jogo, também não injeta nada: o NovaHud escreve o valor no perfil do driver da NVIDIA (o mesmo limite do NVIDIA App) e o driver segura os quadros. A mudança vale na próxima vez que o jogo abrir.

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

- Temperatura e consumo do processador: AMD Ryzen e Intel, com o driver [PawnIO](https://pawnio.eu) (veja abaixo).

O que a placa ou o driver não informar não aparece no overlay. **AMD e Intel ainda não foram testadas em placas de verdade**: a leitura usa os mesmos dados do Gerenciador de Tarefas e o driver da AMD, e foi conferida numa RTX 5070 e com dados simulados. Se algo sair errado na sua, abra uma issue. Os visuais "NVIDIA" e "AMD" são só estilos e funcionam com qualquer placa.

## Instalar

Baixe o `NovaHud-Instalador.exe` em [Releases](https://github.com/LucasArlen/NovaHUD/releases) e abra. Ele não tem assinatura digital, então o SmartScreen do Windows pode avisar: **Mais informações → Executar assim mesmo**. Para remover, use **Configurações → Aplicativos → Aplicativos instalados**.

## Como compilar

Não precisa instalar nada: usa o compilador C# que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Para gerar também o instalador, acrescente `-Instalador`.

Depois abra o `NovaHud.exe`. Para ele abrir com o Windows, ligue **Comportamento → Iniciar com o Windows** no menu; o programa se copia para `C:\Program Files\NovaHud`.

### Temperatura e consumo do processador (opcional)

1. Instale o driver [PawnIO](https://pawnio.eu).
2. Em [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/releases), baixe o módulo do seu processador: `AMDFamily17.bin` (Ryzen, testado com a versão 0.2.12) ou `IntelMSR.bin` (Intel).
3. Coloque o arquivo em `C:\Program Files\NovaHud` e abra o NovaHud de novo.

O módulo é de terceiros (LGPL-2.1) e não faz parte deste repositório. Alguns anti-cheats, como o da FACEIT, já bloquearam o PawnIO; se um jogo reclamar, desinstale o driver. O resto do NovaHud funciona sem ele.

## Atalhos

| Atalho | Função |
|---|---|
| Ctrl+Alt+F8 | Troca o visual |
| Ctrl+Alt+F9 | Abre o menu |
| Ctrl+Alt+F10 | Mostra ou esconde o overlay |
| Ctrl+Alt+F11 | Troca a posição |

Todos podem ser trocados em **Comportamento → Atalhos do teclado**, inclusive por uma tecla sozinha, como F7. Ela deixa de funcionar nos outros programas enquanto o NovaHud estiver aberto.

## Testes

```powershell
powershell -ExecutionPolicy Bypass -File testes\testar.ps1
```

## Aviso

Projeto pessoal, sem vínculo com NVIDIA, AMD ou MSI. As marcas citadas pertencem aos seus donos.

## Licença

[MIT](LICENSE). O módulo do PawnIO, baixado à parte, tem licença própria (LGPL-2.1).
