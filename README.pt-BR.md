<p align="center">
  <img src="docs/images/logo.png" width="96" alt="Logo do GBX Assistant">
</p>

<h1 align="center">GBX Assistant</h1>

<p align="center">
  <b>Diga ao seu PC com Windows o que fazer, por voz ou texto, e veja acontecer.</b><br>
  Um agente de desktop open source com Claude e um companheiro animado na tela.
</p>

<p align="center"><a href="README.md">English</a></p>

---

## Recursos

- **Agente de tela**: vÃª a tela e clica, digita, rola e usa atalhos por vocÃª, com o computer use do Claude.
- **Voz**: aperte <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> e fale. A transcriÃ§Ã£o roda no seu PC com Whisper; as respostas podem ser faladas com as vozes do Windows.
- **Companheiro animado**: um ponteiro que segue o mouse e mostra o que o agente estÃ¡ fazendo.
- **Mostrar em vez de clicar**: pergunte "onde fica...?" e ele aponta o lugar.
- **AprovaÃ§Ã£o para aÃ§Ãµes sÃ©rias**: enviar, publicar, apagar, comprar, enviar formulÃ¡rios, instalar ou mudar configuraÃ§Ãµes do sistema sempre pede sua confirmaÃ§Ã£o.
- **VÃ¡rios monitores**: comeÃ§a no monitor do mouse e segue a janela ativa.
- **Qualquer modelo Claude**: Haiku 5.5 (rÃ¡pido), Sonnet 5.5 ou Opus 5.5, com sua prÃ³pria chave da API.

## Como comeÃ§ar

Baixe o zip em [Releases](../../releases), extraia e rode `GBXAssistant.exe` (Windows 10 ou 11, x64). VocÃª precisa de uma [chave da API da Anthropic](https://console.anthropic.com/).

Para compilar, instale o [.NET 10 SDK](https://dotnet.microsoft.com/download) e rode:

```powershell
git clone https://github.com/humolot/gbx-assistant.git
cd gbx-assistant
.\run.bat
```

## Atalhos

| Atalho | AÃ§Ã£o |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd> | Abre ou fecha o painel |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> | Falar |
| <kbd>Enter</kbd> | Enviar |
| <kbd>Esc</kbd> <kbd>Esc</kbd> | Parar tudo |

## Privacidade

- A chave da API fica criptografada (DPAPI) e sÃ³ vai para `api.anthropic.com`.
- Os prints sÃ³ sÃ£o enviados Ã  API durante uma tarefa e nÃ£o sÃ£o salvos.
- A voz Ã© gravada e transcrita no seu PC.
- Sem hook de teclado.

Mais detalhes no [README em inglÃªs](README.md).

## LicenÃ§a

[MIT](LICENSE) Â© GBX Studios â€“ PanamÃ¡. Projeto independente, sem vÃ­nculo com a Anthropic ou a OpenAI.
