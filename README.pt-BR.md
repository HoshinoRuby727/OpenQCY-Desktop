# OpenQCY Desktop

Controle seus fones QCY pelo Windows: cancelamento de ruído, equalizador, gestos, bateria e mais. Sem celular, conta ou serviço na nuvem.

[Read in English](README.md) · [Licença: MIT](LICENSE)

![Página Visão geral do OpenQCY Desktop procurando os fones](docs/screenshots/overview.pt-BR.png)

## Sobre este fork

Este é um fork de [GiorgioRafael/OpenQCY-Desktop](https://github.com/GiorgioRafael/OpenQCY-Desktop). Ele foi criado porque o repositório original estava inativo havia meses: o último commit é de 5 de setembro de 2026, e os pull requests abertos depois disso não tinham sido incorporados.

O projeto original e a pesquisa sobre o N70 são trabalho de GiorgioRafael. Este fork acrescenta:

- suporte ao QCY MeloBuds Pro
- suporte aos MeloBuds N65, N30 e N60, incorporado dos pull requests [#6](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/6), [#7](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/7) e [#9](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/9) do projeto original
- interface em inglês e português, de acordo com o idioma do Windows
- primeira conexão que mantém as configurações já gravadas nos fones, em vez de substituí-las

## Fones compatíveis

| Modelo | Vendor ID | Situação |
| --- | --- | --- |
| QCY MeloBuds N70 | `23872`, `23877` | Validado em hardware pelo projeto original, firmware 3.0.13 |
| QCY MeloBuds N65 | `32894` | Validado em hardware por quem contribuiu, firmware 2.0.13 |
| QCY MeloBuds N30 | `32881`, `32883` | Validado em hardware por quem contribuiu, firmware 2.0.0.3 |
| QCY MeloBuds N60 | `23874`, `23879` | **Experimental.** Usa os comandos do N70, com base em um catálogo público. Precisa de mais testes em hardware |
| QCY MeloBuds Pro | `19786` | **Experimental.** A descoberta e a conexão funcionam em hardware real. A alteração de configurações ainda não foi verificada |

O código do N65, do N30 e do N60 foi adaptado ao ser incorporado a este fork, e o resultado só foi testado com fones simulados. Se você tem um deles, correções e resultados de testes são bem-vindos em um pull request.

A QCY vende um segundo produto chamado "MeloBuds Pro", com vendor ID `36978`. Ele usa comandos diferentes e **não** é compatível. O aplicativo confere o vendor ID, portanto não se conecta a ele por engano.

## Recursos

| | N70, N60 | N65 | N30 | MeloBuds Pro |
| --- | :---: | :---: | :---: | :---: |
| Bateria de cada fone e do estojo | ✓ | ✓ | ✓ | ✓ |
| Cancelamento de ruído e transparência | ✓ | ✓ | ✓ | ✓ |
| Cenas de cancelamento de ruído | ✓ | | ✓ | ✓ |
| Intensidade ajustável do controle de ruído | | | | ✓ |
| Equalizador personalizado | Dez bandas | Paramétrico, com curvas salvas | Dez bandas | Dez bandas |
| Predefinições de equalizador | Depende do firmware | ✓ | | ✓ |
| Equalizador dinâmico | | ✓ | | |
| Balanço dos canais | | ✓ | | ✓ |
| Gestos de toque | ✓ | ✓ | | ✓ |
| LDAC e modo jogo | ✓ | ✓ | ✓ | ✓ |
| Multiponto, modo sono, desligamento automático | ✓ | | ✓ | ✓ |
| Encontrar meus fones | | | | ✓ |

Exceto no N65, a detecção de uso, a redução de vento e o volume dos avisos funcionam quando os fones têm suporte.

O aplicativo também fica na bandeja do sistema e pode iniciar com o Windows.

Ele também pode reaplicar seu perfil quando os fones se reconectam. Essa opção vem desativada, e a atualização a partir de uma versão anterior a desativa uma vez. A reaplicação automática nunca envia configurações que reiniciam a conexão dos fones, como LDAC e multiponto, porque isso poderia prender alguns modelos em um ciclo de reinícios.

## Instalação

Baixe o [OpenQCY-Desktop-Setup.exe](https://github.com/HoshinoRuby727/OpenQCY-Desktop/releases/latest/download/OpenQCY-Desktop-Setup.exe) e execute-o. É preciso ter o Windows 11 (x64). Há também um ZIP portátil e os checksums na [página de versões](https://github.com/HoshinoRuby727/OpenQCY-Desktop/releases/latest).

Os arquivos não são assinados, então o SmartScreen do Windows pode exibir um aviso.

### Compilar o código

Você precisa do [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/HoshinoRuby727/OpenQCY-Desktop.git
cd OpenQCY-Desktop
dotnet run -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
```

Para gerar o instalador, instale também o Inno Setup 6.7 ou mais recente e execute:

```powershell
pwsh ./scripts/build-installer.ps1 -Version 0.3.0
```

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

A ferramenta de diagnóstico mostra o que os fones informam. Ela só faz leituras, exceto com estas duas opções:

- `--disable-wear-detection` desativa a detecção de uso.
- `--n65-write-test` altera configurações do N65 para testá-las e depois as restaura.

Se os fones não forem encontrados, `--raw` lista os anúncios Bluetooth próximos. O aplicativo também registra erros em `%LOCALAPPDATA%\OpenQCY Desktop\diagnostics.log`. Os dois ajudam em relatos de problemas, mas remova antes os endereços Bluetooth e os nomes de dispositivos.

- [Arquitetura](docs/architecture.md)
- [Pesquisa do protocolo](docs/protocol-research.md) e [pesquisa do protocolo do N65](docs/n65-protocol-research.md)
- [Como contribuir](CONTRIBUTING.md)
- [Publicação de versões](docs/releasing.md)

## Privacidade e segurança

Tudo fica no seu PC. Não há telemetria, e atualizações de firmware estão fora do escopo. O aplicativo só envia comandos respaldados por documentação pública ou capturas em hardware, e relê as configurações quando o protocolo permite.

## Créditos

- [GiorgioRafael](https://github.com/GiorgioRafael), autor do projeto original
- [MatheusFerreiraS](https://github.com/MatheusFerreiraS), pelo suporte ao N65
- [edgarscn](https://github.com/edgarscn), pelo suporte ao N30
- [K1at3s](https://github.com/K1at3s), pelo suporte ao N60
- [HttpKiwi/OpenQCY](https://github.com/HttpKiwi/OpenQCY) e [hui1601/Quicky](https://github.com/hui1601/Quicky), pelas informações públicas sobre o protocolo

Este é um projeto comunitário independente, sem afiliação ou endosso da QCY ou da Dongguan Hele Electronics Co., Ltd. QCY e MeloBuds são marcas de seus respectivos proprietários.
