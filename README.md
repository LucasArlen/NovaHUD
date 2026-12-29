<h1><picture><source media="(prefers-color-scheme: dark)" srcset="docs/logo-escuro.png"><img src="docs/logo-claro.png" alt="Nova Pulse" width="326"></picture></h1>

Overlay de desempenho para jogos no Windows. Mostra FPS, frametime e dados da placa de vídeo e do processador, sem injetar código no jogo. Antes chamado NovaHud.

**[Baixar a versão mais recente](https://github.com/LucasArlen/NovaPulse/releases/latest)** · Windows 10 e 11 · Gratuito · Código aberto (MIT)

![Os cinco visuais](docs/visuais.png)

*Imagens com dados simulados.*

## Funções

### Medição
- FPS, frametime, 1% low e 0,1% low
- FPS base, sem os quadros gerados por Frame Generation
- Placa de vídeo: uso, temperatura, consumo, clock e VRAM
- Processador e memória: uso, temperatura, consumo, clock e RAM
- API gráfica, resolução e taxa de atualização
- Tecnologias ativas no jogo: RT, DLSS, Frame Generation, Ray Reconstruction, FSR e XeSS
- Modo Completo: gargalo, latência, núcleo mais usado, ventoinha, power limit e clock da VRAM

### Travadas e sessões
- Resumo ao fechar o jogo: FPS médio, 1% low, travadas e linha do tempo
- Causa provável de cada travada, como VRAM cheia, disco ou outro programa (estimativa)
- Aviso da causa durante o jogo, opcional
- Comparação entre sessões, com anotações

### Aparência
- Cinco visuais: Cápsula, NVIDIA, AMD, Clássico e Retrô
- Posição, tamanho, fonte, cor e opacidade ajustáveis
- Perfil por jogo
- Controle pelo menu rápido do [Nova Orbit](https://github.com/LucasArlen/NovaOrbit), sem atalhos de teclado

### Limitador de FPS
- Geral ou por jogo, aplicado pelo driver da NVIDIA
- Vale a partir da próxima abertura do jogo

## Capturas de tela

| Menu | Sessões |
|---|---|
| ![Menu](docs/menu.png) | ![Sessões](docs/sessoes.png) |

## Compatibilidade

| Placa de vídeo | NVIDIA | AMD | Intel |
|---|:---:|:---:|:---:|
| Uso, temperatura, clock e VRAM | Sim | Sim | Sim |
| Consumo em watts | Sim | Sim | Não |
| Limitador de FPS | Sim | Não | Não |
| Testado em placa real | RTX 5070 | Não | Não |

| Processador | AMD Ryzen | Intel |
|---|:---:|:---:|
| Uso e clock | Sim | Sim |
| Temperatura e consumo | Com PawnIO | Com PawnIO e `IntelMSR.bin` |

A leitura de placas AMD e Intel foi verificada apenas com dados simulados. Valores que a placa ou o driver não informam ficam ocultos. Os visuais NVIDIA e AMD são apenas estilos e funcionam com qualquer placa.

## Requisitos

- Windows 10 ou 11, 64 bits
- .NET Framework 4.8, já incluído no Windows
- Permissão de administrador, exigida pelo Windows para a leitura do FPS

## Instalação

1. Baixe o `NovaPulse-Instalador.exe` em [Releases](https://github.com/LucasArlen/NovaPulse/releases/latest).
2. Execute o instalador e aceite o pedido de administrador.
3. Se o SmartScreen aparecer, clique em **Mais informações → Executar assim mesmo**. O instalador não tem assinatura digital.

Para atualizar, execute o instalador novo. Ajustes, perfis e sessões são mantidos, inclusive os do NovaHud.

Para remover, use **Configurações → Aplicativos → Aplicativos instalados**.

### Temperatura e consumo do processador (opcional)

1. Instale o [PawnIO](https://pawnio.eu), um driver gratuito e de código aberto.
2. **AMD Ryzen:** nenhum passo adicional. Os valores aparecem em até 30 segundos.
3. **Intel:** baixe o `IntelMSR.bin` em [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/releases) e copie para `C:\Program Files\Nova Pulse`.

Na FACEIT, use o PawnIO 2.1.0 ou superior. Versões anteriores impedem o anti-cheat de abrir.

## Atalhos

| Atalho | Função |
|---|---|
| Ctrl+Alt+F8 | Trocar o visual |
| Ctrl+Alt+F9 | Abrir o menu |
| Ctrl+Alt+F10 | Mostrar ou ocultar o overlay |
| Ctrl+Alt+F11 | Trocar a posição |

Os atalhos podem ser alterados em **Comportamento → Atalhos do teclado**. Uma tecla sozinha, como F7, deixa de funcionar nos outros programas enquanto o Nova Pulse estiver aberto.

## Funcionamento

- O FPS é lido dos eventos do Windows (ETW).
- O overlay é uma janela transparente sobre a tela.
- O limitador grava o valor no perfil do driver, o mesmo usado pelo NVIDIA App.

## Como compilar

Usa o compilador C# incluído no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

- Para gerar o instalador, acrescente `-Instalador`.
- Para incluir a leitura do Ryzen, coloque o `AMDFamily17.bin` 0.2.12, do [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/tree/0.2.12), em `src` antes de compilar. O instalador publicado já o inclui.

Testes:

```powershell
powershell -ExecutionPolicy Bypass -File testes\testar.ps1
```

## Suporte

Problemas e sugestões: [Issues](https://github.com/LucasArlen/NovaPulse/issues). Informe o jogo, a placa de vídeo e o processador.

## Projeto relacionado

[Nova Orbit](https://github.com/LucasArlen/NovaOrbit): launcher de jogos com interface para controle.

## Licença

[MIT](LICENSE). O instalador inclui o módulo `AMDFamily17.bin`, do projeto [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/tree/0.2.12), sem alterações e sob a [LGPL-2.1](src/PawnIO.Modules.txt).

Projeto independente, sem vínculo com NVIDIA, AMD, Intel ou MSI. As marcas pertencem aos respectivos donos.
