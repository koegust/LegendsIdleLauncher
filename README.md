<p align="center">
  <img src="docs/Lancamentos/Capa.png" width="100%" alt="Legends Idle Launcher · Jogo, Wiki e lives na mesma janela.">
</p>

<h1 align="center">Legends Idle Launcher</h1>

<p align="center">Launcher não oficial para Windows 10 e 11 · x64</p>

<p align="center">
  <a href="https://github.com/koegust/LegendsIdleLauncher/releases/latest/download/LegendsIdleLauncher-win-Setup.exe"><img alt="Baixar instalador para Windows x64" src="https://img.shields.io/badge/BAIXAR%20PARA%20WINDOWS-x64-E7BF72?style=for-the-badge&amp;labelColor=142536"></a>
</p>

<p align="center">
  <a href="https://github.com/koegust/LegendsIdleLauncher/releases/latest">Notas da versão</a> ·
  <a href="#primeiros-passos">Primeiros passos</a> ·
  <a href="https://github.com/koegust/LegendsIdleLauncher/issues/new">Relatar problema</a>
</p>

## Primeiros passos

1. [Baixe o instalador para Windows](https://github.com/koegust/LegendsIdleLauncher/releases/latest/download/LegendsIdleLauncher-win-Setup.exe). É o único arquivo necessário.
2. Execute **LegendsIdleLauncher-win-Setup.exe**. Escolha uma pasta nova ou vazia, marque os atalhos desejados e clique em **Instalar**. O instalador inclui o .NET e verifica o Microsoft Edge WebView2. Mantenha a internet conectada.
3. Ao concluir, marque **Abrir o launcher agora** e clique em **Finalizar**. Clique em **Jogar** e entre na sua conta do jogo.
4. Clique em **Começar** para explorar a barra de ferramentas. O guia também fica em **Configurações → Suporte**.

> O instalador ainda não tem assinatura digital. O Windows pode mostrar um aviso de editor desconhecido. Confira a origem e o SHA-256 nas notas da versão antes de executar o arquivo.

Se você já tem a v0.1.1, abra o launcher e clique em **Atualizar** quando solicitado. A atualização mantém a pasta atual.

![Opções de instalação](docs/Lancamentos/Instalador-0.1.2.png)

## Durante a partida

| Recurso | Como usar |
| --- | --- |
| Wiki | Abra **Ferramentas → Wiki**. Volte para a aba Jogo sem perder a página. |
| Multiview | Em **Lives → Parceiros** no jogo, clique em Twitch ou Kick. Ajuste o áudio de cada plataforma e escolha o chat. |
| Abas | Clique com o botão direito em uma aba de site para fixar, recarregar ou reabrir a última aba fechada. |
| Extensões | Em **Ferramentas → Extensões**, escolha uma pasta de origem confiável. As extensões são opcionais. |
| Desempenho | Use o indicador da barra para consultar FPS da interface, latência, CPU e GPU. |
| Tela cheia | Pressione **F11**. Recolha a barra pela seta e aproxime o mouse da borda superior para revelá-la. |

## Atualizações e suporte

O launcher instalado procura novas versões automaticamente. Quando aparecer **Atualizar**, clique e aguarde o reinício. As atualizações são obrigatórias. Você só precisa baixar o instalador na primeira vez.

Para relatar uma falha, informe a versão do launcher, o Windows utilizado e os passos para reproduzir o problema. Evite publicar dados pessoais, senhas ou códigos de acesso. Para remover o launcher, use **Aplicativos instalados** nas configurações do Windows.

<details>
<summary>Compilar no Windows</summary>

Use o SDK .NET 10, o Microsoft Edge WebView2 Runtime e o Windows x64. Na raiz do projeto, execute os comandos abaixo.

```powershell
dotnet restore
dotnet build
dotnet run --no-build
```

A interface usa WPF e os controles WebView2. A pasta `src` separa a janela principal em `Shell`, as transmissões em `Live`, as ferramentas em `Tools` e as atualizações em `Updates`. Os estilos ficam em `Themes`. O empacotamento para Windows usa Velopack e o script `scripts/Empacotar.ps1`.

</details>

---

Projeto independente da comunidade. Legends Idle, as marcas e os materiais visuais pertencem aos respectivos titulares.
