#!/usr/bin/env bash
# Atualiza as imagens do README a partir dos testes de interface (sem tirar print à mão):
#   docs/extratag-tour.gif    ← quadros do ReadmeTourTests (do estado vazio às sugestões)
#   docs/screenshot-claro.png ← captura 04-sugestoes
#   docs/screenshot-escuro.png← captura 03-tema-escuro
# Precisa do ImageMagick 7 (comando "magick").
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet test tests/Extratag.App.Tests

shots=tests/Extratag.App.Tests/bin/Debug/net10.0/screenshots
args=()
for frame in "$shots"/tour/*.png; do
    case "$(basename "$frame")" in
        07.png | 09.png) delay=320 ;;   # sugestões e gráfico final: mais tempo na tela
        *) delay=170 ;;
    esac
    args+=(-delay "$delay" "$frame")
done

magick "${args[@]}" -resize 960x -loop 0 -layers Optimize docs/extratag-tour.gif
cp "$shots/04-sugestoes.png" docs/screenshot-claro.png
cp "$shots/03-tema-escuro.png" docs/screenshot-escuro.png
ls -lh docs/extratag-tour.gif docs/screenshot-claro.png docs/screenshot-escuro.png
