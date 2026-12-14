# Ultimate Custom Poses

A pose, animation and photo mod for **My Dystopian Robot Girlfriend** on **Mac**.
Press **F9** in game to get full control over her Live2D model.

*by BadOwlWitch* · English · [Русский](#русский) · [Українська](#українська) · [Português (Brasil)](#português-brasil)

<p>
  <img src="docs/panel.jpg" width="49%">
  <img src="docs/wave.gif" width="26%">
</p>
<p>
  <img src="docs/dance.gif" height="300">
  <img src="docs/talking.gif" height="300">
</p>

## Features

- **Presets**: emotions, poses, tail shapes, leg stances and figures in one click
- **Sliders**: every model parameter with a plain-language name
- **Animate**: dances, breathing, tail wag, dozing off; her eyes follow your cursor
- **Speech**: she says your text in her own speech bubble, with lip sync
- **Animator**: chain saved poses and get a looping GIF
- **Photo / GIF**: photo mode, transparent PNG, GIFs and a Telegram sticker pack

## Download and install

1. Download the zip for your language from **[Releases](../../releases)**: EN, RU, UK or PT-BR.
2. Unzip it, right-click **MDRG with Ultimate Custom Poses** and choose **Open**. You only need to do this the first time, because the mod isn't signed by Apple.
3. Always start the game through this launcher, then press **F9**.

You need the Mac version of the game (Apple Silicon or Intel). The mod was tested on 0.97.12.
It doesn't change your saves or the game files.

| Key | Action |
|---|---|
| F9 | Mod panel |
| F10 | Hide the game's interface |
| F12 | Screenshot |

## Building from source

You need the game installed in `~/Applications` and the .NET SDK (`brew install dotnet`).

```bash
./build.sh          # dist/MacTools.dll (Russian UI)
./build.sh en       # dist/en/ (en | ru | uk | pt-br)
./package.sh        # packages/UltimateCustomPoses-{RU,EN,UK,PT-BR}.zip
```

`src/loader.c` is a small native loader injected with `DYLD_INSERT_LIBRARIES`. It starts the C# part of the mod inside the game's Mono runtime. Translations are in `i18n/`.

---

## Русский

Мод для Mac-версии **My Dystopian Robot Girlfriend**: позы, эмоции, анимации, реплики с движением губ, фото без фона, GIF и стикеры.

**Установка:**
1. Скачай архив RU в разделе **[Releases](../../releases)** и распакуй.
2. Нажми правой кнопкой по «MDRG с Ultimate Custom Poses» и выбери «Открыть».
3. Запускай игру только через этот ярлык, а в игре нажми **F9**.

Сохранения мод не трогает.

## Українська

Мод для Mac-версії **My Dystopian Robot Girlfriend**: пози, емоції, анімації, репліки з рухом губ, фото без фону, GIF і стікери.

**Встановлення:**
1. Завантаж архів UK у розділі **[Releases](../../releases)** і розпакуй.
2. Натисни правою кнопкою по «MDRG з Ultimate Custom Poses» і вибери «Відкрити».
3. Запускай гру лише через цей ярлик, а в грі натисни **F9**.

Збереження мод не чіпає.

## Português (Brasil)

Mod para a versão Mac de **My Dystopian Robot Girlfriend**: poses, emoções, animações, falas com sincronização labial, fotos sem fundo, GIFs e figurinhas.

**Instalação:**
1. Baixe o arquivo PT-BR em **[Releases](../../releases)** e descompacte.
2. Clique com o botão direito em «MDRG com Ultimate Custom Poses» e escolha «Abrir».
3. Inicie o jogo sempre por este atalho e pressione **F9** no jogo.

Seus saves não são alterados.

---

Unofficial fan mod. It isn't affiliated with the game's developers. The code is released under the [MIT license](LICENSE).
