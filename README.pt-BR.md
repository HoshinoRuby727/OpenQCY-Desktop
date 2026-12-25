# OpenQCY Desktop

Controle seus fones QCY pelo Windows: cancelamento de ruído, equalizador, gestos, bateria e mais. Sem celular, conta ou serviço na nuvem.

[Read in English](README.md) · [Licença: MIT](LICENSE)

![OpenQCY Desktop com um MeloBuds N70](docs/screenshots/main.png)

## Sobre este fork

Este é um fork de [GiorgioRafael/OpenQCY-Desktop](https://github.com/GiorgioRafael/OpenQCY-Desktop). Ele foi criado porque o repositório original estava inativo havia meses: o último commit é de 5 de setembro de 2026, e os pull requests abertos depois disso não tinham sido incorporados.

O projeto original e a pesquisa sobre o N70 são trabalho de GiorgioRafael. Este fork acrescenta:

- suporte ao QCY MeloBuds Pro
- interface em inglês e português, de acordo com o idioma do Windows
- primeira conexão que mantém as configurações já gravadas nos fones, em vez de substituí-las

## Fones compatíveis

| Modelo | Vendor ID | Situação |
| --- | --- | --- |
| QCY MeloBuds N70 | `23872`, `23877` | Validado em hardware pelo projeto original, firmware 3.0.13 |
| QCY MeloBuds Pro | `19786` | **Experimental.** A descoberta e a conexão funcionam em hardware real. A alteração de configurações ainda não foi verificada |

A QCY vende um segundo produto chamado "MeloBuds Pro", com vendor ID `36978`. Ele usa comandos diferentes e **não** é compatível. O aplicativo confere o vendor ID, portanto não se conecta a ele por engano.

## Recursos

| | N70 | MeloBuds Pro |
| --- | :---: | :---: |
| Bateria de cada fone e do estojo | ✓ | ✓ |
| Cenas de cancelamento de ruído e transparência | ✓ | ✓ |
| Intensidade ajustável do controle de ruído | | ✓ |
| Equalizador de dez bandas | ✓ | ✓ |
| Presets de equalizador | Depende do firmware | ✓ |
| Balanço dos canais | | ✓ |
| Gestos de toque | ✓ | ✓ |
| LDAC, multiponto, modo jogo, modo sono | ✓ | ✓ |
| Desligamento automático | ✓ | ✓ |
| Encontrar meus fones | | ✓ |

A detecção de uso, a redução de vento e o volume dos avisos funcionam quando os fones informam que têm suporte. Os gestos exibidos são os que os seus fones informam.

O aplicativo também fica na bandeja do sistema, pode iniciar com o Windows e pode reaplicar seu perfil quando os fones se reconectam.

## Instalação

Este fork ainda não publicou uma versão, então é preciso compilar o código. Você precisa do Windows 11 e do [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/HoshinoRuby727/OpenQCY-Desktop.git
cd OpenQCY-Desktop
dotnet run -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
```

Para gerar o instalador, instale também o Inno Setup 6.7 ou mais recente e execute:

```powershell
pwsh ./scripts/build-installer.ps1 -Version 0.2.0
```

As compilações não são assinadas, então o SmartScreen do Windows pode exibir um aviso.

## Como conectar

1. Emparelhe os fones com o Windows normalmente.
2. Feche o aplicativo da QCY no celular. Ele pode ocupar a conexão de controle.
3. Abra o OpenQCY Desktop.

Se os fones não forem encontrados, guarde-os no estojo, feche-o por alguns segundos e abra-o perto do PC. O canal de controle usa Bluetooth Low Energy, e os fones podem anunciá-lo só por pouco tempo. O aplicativo tenta de novo a cada 30 segundos.

## Idioma

A interface aparece em português quando o idioma de exibição do Windows é português, e em inglês nos demais casos. Para escolher manualmente, defina a variável de ambiente `OPENQCY_LANGUAGE` como `en` ou `pt-BR` antes de abrir o aplicativo. Os erros técnicos de Bluetooth aparecem sempre em inglês.

## Desenvolvimento

```powershell
dotnet test tests/OpenQCY.Desktop.Tests.csproj -c Release
dotnet run --project Diagnostics/OpenQCY.Probe
```

A ferramenta de diagnóstico mostra o que os fones informam e não altera nada, a menos que você use `--disable-wear-detection`. A saída ajuda em relatos de problemas, mas remova antes os endereços Bluetooth.

- [Arquitetura](docs/architecture.md)
- [Pesquisa do protocolo](docs/protocol-research.md)
- [Como contribuir](CONTRIBUTING.md)
- [Publicação de versões](docs/releasing.md)

## Privacidade e segurança

Tudo fica no seu PC. Não há telemetria, e atualizações de firmware estão fora do escopo. O aplicativo só envia comandos respaldados por documentação pública ou capturas em hardware, e relê as configurações quando o protocolo permite.

## Créditos

- [GiorgioRafael](https://github.com/GiorgioRafael), autor do projeto original
- [HttpKiwi/OpenQCY](https://github.com/HttpKiwi/OpenQCY) e [hui1601/Quicky](https://github.com/hui1601/Quicky), pelas informações públicas sobre o protocolo

Este é um projeto comunitário independente, sem afiliação ou endosso da QCY ou da Dongguan Hele Electronics Co., Ltd. QCY e MeloBuds são marcas de seus respectivos proprietários.
