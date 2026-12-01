# Band Brazil

Jogo de ritmo no estilo Guitar Hero sobre a música brasileira, feito em Unity 6 para o trabalho em grupo da UNIFOR.

## ⬇️ Baixar o jogo (Windows)

**[Clique aqui para baixar o Band Brazil (.zip)](https://github.com/NicoQuei/Band-Brazil/releases/latest/download/Band-Brazil-Windows.zip)**

1. Baixe o `.zip` e extraia em qualquer pasta.
2. Abra a pasta `Band Brazil` e execute **`Rock in Brazil.exe`**.
3. Se o Windows mostrar "O Windows protegeu o computador", clique em **Mais informações → Executar assim mesmo**.

Todas as versões ficam na página de [Releases](https://github.com/NicoQuei/Band-Brazil/releases).

### 🎸 Jogar com a guitarra do Wii
Para usar a guitarra de Guitar Hero do Wii no PC, é preciso o **WiitarThing**, que faz a guitarra ser reconhecida como um controle de Xbox 360:

**[Baixar o WiitarThing](https://github.com/TheNathannator/WiitarThing/releases)**

1. Baixe e instale também o [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases), que é obrigatório para o WiitarThing funcionar.
2. Abra o WiitarThing como administrador e conecte o Wiimote (com a guitarra encaixada) por Bluetooth.
3. Com a guitarra conectada, abra o Band Brazil.

## Equipe
- **Enrico** – Líder do projeto
- **Diogo** – Co-líder
- **Nicolas** – Desenvolvedor
- **Maurício** – UI/UX Design

## O que tem no jogo
- **Modo Carreira:** a história de uma banda de Fortaleza viajando pelo Brasil até o Festival Rock in Brazil, com diálogos, metas por show, fãs e uma escolha que muda o final.
- **Mapa do Brasil:** escolha uma região e toque as músicas de lá, com ficha cultural de cada uma.
- **Lista de músicas:** todas as músicas, brasileiras e internacionais.
- **Palco 3D** gerado por código: plateia animada, banda, telão de LED, pirotecnia, fogos e luzes com o tema de cada região.
- **Charts no formato `.chart`** (Clone Hero), com 4 dificuldades, Poder Estelar, notas longas e partes da música.
- **Configurações:** menu de pausa, troca de teclas, sincronia de áudio e suporte a guitarra/controle.

## Como rodar a partir do código-fonte
1. Crie um projeto novo no Unity 6 (template 3D ou Universal 3D).
2. Copie a pasta `Assets` deste repositório para dentro do projeto.
3. Na cena, crie um objeto vazio (`GameObject > Create Empty`) e adicione o script `RhythmGame`.
4. Salve a cena e aperte **Play**.

**Teclas padrão:** `A S D K L` (notas), `ESPAÇO` (Poder Estelar), `ESC` (pausa, onde dá pra trocar as teclas).

## Estrutura
```
Assets/
  RhythmGame.cs              todo o código do jogo
  Resources/
    Musicas/lista.txt        lista de músicas: Pasta;segundo da prévia;região
    Musicas/<Pasta>/         notes.chart.txt, song.ogg, album.jpg, ficha.txt, cenario.png
    Mapa/                    regiões do mapa do Brasil e textos culturais
    Cenarios/                fundos de cada região
    UI/                      fonte e logo
```

### Adicionar uma música
1. Crie `Assets/Resources/Musicas/NomeDaPasta/` com `notes.chart.txt` (o `.chart` renomeado) e `song.ogg`. A capa `album.jpg`, a ficha `ficha.txt` e o cenário `cenario.png` são opcionais.
2. Adicione a linha `NomeDaPasta;30;nordeste` em `lista.txt`. As regiões são `norte`, `nordeste`, `centro_oeste`, `sudeste` e `sul`; use `livre` para músicas de fora do Brasil.

## Aviso
As músicas são de seus respectivos artistas e foram usadas apenas para fins acadêmicos, sem fins comerciais.
