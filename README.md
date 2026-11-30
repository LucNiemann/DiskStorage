# DiskStorage

🇧🇷 Português · [🇺🇸 English](README.en.md)

Programa para Windows que mostra o que está enchendo o disco e ajuda a liberar espaço: pastas e arquivos maiores, programas instalados por tamanho e uma limpeza rápida das partes seguras do sistema.

**[⬇ Baixar a última versão](../../releases/latest/download/DiskStorage.exe)**

> O programa está em português e inglês: abre no idioma do Windows e dá para trocar no canto de cima da janela.

## O que ele faz

- **Pastas** — analisa o disco e lista as pastas da maior para a menor. Dois cliques entram na pasta, até achar o que ocupa espaço. Pastas com 10% ou mais ficam em vermelho.
- **Maiores arquivos** — os 200 maiores arquivos do disco, com opção de mostrar no Explorer ou apagar.
- **Programas** — programas instalados ordenados por tamanho, com botão para abrir o desinstalador.
- **Limpeza rápida** — calcula e limpa:
  - temporários dos usuários e do Windows
  - cache do Windows Update e da Otimização de Entrega
  - relatórios de erro e despejos de memória
  - lixeira
  - opcionais: cache dos navegadores, hibernação, restos de atualização (Windows.old) e limpeza de componentes do Windows (WinSxS)

Proteções: não deixa apagar a raiz do disco nem as pastas essenciais do sistema (Windows, Program Files, ProgramData, Users) e pede confirmação mostrando o tamanho antes de apagar qualquer coisa. O que é apagado **não vai para a lixeira**.

Precisa rodar como administrador (o próprio programa pede).

## Como o .exe é gerado

Toda vez que o código em `src/` muda, o GitHub Actions compila o `DiskStorage.exe` numa máquina Windows e publica uma nova versão em **Releases**. O link de download acima sempre aponta para a mais recente.

Para compilar no seu próprio PC: entre em `src/` e dê dois cliques em `COMPILAR.bat`.

## Estrutura

```
src/                    código do programa
  DiskStorage.cs
  app.manifest          pede permissão de administrador
  icone.ico             ícone do programa
  versao.txt            versão publicada
  COMPILAR.bat          compila localmente
docs/index.html         página do GitHub Pages (português / inglês)
.github/workflows/      compilação automática
```
