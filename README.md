# NovaHud

Overlay de desempenho para jogos no Windows 11, feito para conviver com mods: ele **não injeta nada no jogo**. O FPS vem dos eventos que o próprio Windows emite (ETW), e o painel é uma janela transparente por cima da tela.

![Os cinco visuais](docs/visuais.png)

*Imagens com dados simulados.*

## O que ele mostra

- FPS, frametime, 1% low e 0,1% low. Com Frame Generation, também o **FPS base** (os quadros que o jogo desenhou).
- Placa de vídeo e processador: uso, temperatura, consumo, clock e memória.
- Tecnologias em uso, que aparecem e somem conforme você liga e desliga no jogo: RT, DLSS, FG (Frame Generation), RR (Ray Reconstruction), FSR, XeSS.
- Modo Completo: gargalo, latência, núcleo mais usado, ventoinha, power limit e clock da VRAM.
- A causa provável de cada travada (VRAM cheia, disco, outro programa...).
- Resumo da partida ao fechar o jogo, com comparação entre sessões.

Há cinco visuais (Cápsula, NVIDIA, AMD, Clássico e Retrô), ajuste livre de posição e tamanho, e perfil por jogo. Dois cliques no número ao lado de uma barra abrem a edição, para digitar o valor exato.

O **limitador de FPS**, geral ou por jogo, também não injeta nada: o NovaHud escreve o valor no perfil do driver da NVIDIA (o mesmo limite do NVIDIA App) e o driver segura os quadros. A mudança vale na próxima vez que o jogo abrir.

![Menu](docs/menu.png)

![Sessões](docs/sessoes.png)

## Requisitos

- Windows 10 ou 11 de 64 bits. O .NET Framework 4.8 já vem nele.
- Permissão de administrador, exigida pelo Windows para ler o FPS.
- **Placa NVIDIA** para os dados da placa de vídeo, lidos pelo driver dela (NVML), e para o limitador de FPS. Com placas AMD ou Intel, essa parte não aparece. O visual "AMD" é só o estilo.
- Temperatura e consumo do processador: só AMD Ryzen e com o driver [PawnIO](https://pawnio.eu) (veja abaixo).

## Como compilar

Não precisa instalar nada: usa o compilador C# que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Depois abra o `NovaHud.exe`. Para ele abrir com o Windows, ligue **Comportamento → Iniciar com o Windows** no menu; o programa se copia para `C:\Program Files\NovaHud`.

### Temperatura e consumo do Ryzen (opcional)

1. Instale o driver [PawnIO](https://pawnio.eu).
2. Baixe o `AMDFamily17.bin` em [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/releases) (testado com a versão 0.2.12) e coloque em `src\`.
3. Compile de novo.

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
