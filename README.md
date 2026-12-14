# NetControlPlus Launcher

Instalador do NetControlPlus para Windows 10 e 11 (64 bits). Confere o computador, instala o programa, o servidor da loja e o banco de dados, e desfaz tudo se algo falhar.

## Gerar

Precisa do código do netcontrolplus-desktop ao lado desta pasta (ou em `NCP_DESKTOP`), do SDK do .NET 10 e do PostgreSQL 18.

```
node montar_pacote.js
node montar_instalador.js teste
```

Este repositório é público: não coloque aqui senhas, chaves, certificados nem endereços internos.
