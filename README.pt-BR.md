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

- **Agente de tela**: vê a tela e clica, digita, rola e usa atalhos por você, com o computer use do Claude.
- **Voz**: aperte <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> e fale. A transcrição roda no seu PC com Whisper; as respostas podem ser faladas com as vozes do Windows.
- **Companheiro animado**: um ponteiro que segue o mouse e mostra o que o agente está fazendo.
- **Mostrar em vez de clicar**: pergunte "onde fica...?" e ele aponta o lugar.
- **Aprovação para ações sérias**: enviar, publicar, apagar, comprar, enviar formulários, instalar ou mudar configurações do sistema sempre pede sua confirmação.
- **Vários monitores**: começa no monitor do mouse e segue a janela ativa.
- **Qualquer modelo Claude**: Haiku 5.5 (rápido), Sonnet 5.5 ou Opus 5.5, com sua própria chave da API.

## Como começar

Baixe o zip em [Releases](../../releases), extraia e rode `GBXAssistant.exe` (Windows 10 ou 11, x64). Você precisa de uma [chave da API da Anthropic](https://console.anthropic.com/).

Para compilar, instale o [.NET 10 SDK](https://dotnet.microsoft.com/download) e rode:

```powershell
git clone https://github.com/humolot/gbx-assistant.git
cd gbx-assistant
.\run.bat
```

## Atalhos

| Atalho | Ação |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd> | Abre ou fecha o painel |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> | Falar |
| <kbd>Enter</kbd> | Enviar |
| <kbd>Esc</kbd> <kbd>Esc</kbd> | Parar tudo |

## Privacidade

- A chave da API fica criptografada (DPAPI) e só vai para `api.anthropic.com`.
- Os prints só são enviados à API durante uma tarefa e não são salvos.
- A voz é gravada e transcrita no seu PC.
- Sem hook de teclado.

Mais detalhes no [README em inglês](README.md).

## Licença

[MIT](LICENSE) © GBX Studios – Panamá. Projeto independente, sem vínculo com a Anthropic ou a OpenAI.
