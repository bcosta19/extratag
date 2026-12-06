#!/usr/bin/env bash
# Atualiza as imagens do README a partir dos testes de interface.
# Precisa do ImageMagick 7, com acesso à fonte Liberation Sans.
set -euo pipefail
cd "$(dirname "$0")/.."

test_output=tests/Extratag.App.Tests/bin/Debug/net10.0
dotnet build tests/Extratag.App.Tests "$@" --configuration Debug
dotnet "$test_output/Extratag.App.Tests.dll"

shots=$test_output/screenshots
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT

# Identificador da captura | duração em centésimos de segundo | título | instrução
steps=(
    'importar|300|Importe extratos e faturas|Clique em Importar PDFs e escolha os arquivos. Aqui usamos 6 PDFs fictícios.'
    'lancamentos|330|Encontre lançamentos pela busca|Depois da importação, a lista e o gráfico são preenchidos. Comece buscando por “uber”.'
    'transporte|420|Crie a etiqueta Transporte|Marque 3 corridas de Uber, digite Transporte no campo Nova etiqueta e clique em Criar.'
    'mercado|420|Crie a etiqueta Mercado|Limpe a busca, procure “supermercado” e aplique Mercado a outras 3 linhas.'
    'sugestoes|490|Veja o que o Extratag aprendeu|Com 6 exemplos, o modelo gera 18 sugestões no seu computador. Abra Com sugestão para revisar.'
    'aceitar|380|Aceite uma sugestão|Clique na etiqueta tracejada “Transporte?” para aplicá-la a este lançamento.'
    'recusar|380|Recuse uma sugestão|Clique no × ao lado de “Mercado?” para descartar a sugestão dessa linha.'
    'lote|370|Aceite as sugestões restantes|Depois de revisar, use o botão azul para aplicar as 16 etiquetas sugeridas de uma vez.'
    'revisado|330|Confira o resultado da revisão|A fila fica vazia. Use Desfazer se quiser reverter o último aceite em lote.'
    'grafico|420|Veja os gastos por etiqueta|Volte para Todos e selecione Transporte em Filtrar gráfico para ver só os gastos da categoria.'
)

read -r width < <(magick identify -ping -format '%w\n' "$shots/tour/importar.png")
header=112
args=()
for step in "${!steps[@]}"; do
    IFS='|' read -r name delay title description <<< "${steps[step]}"
    printf -v progress '%02d / %02d' "$((step + 1))" "${#steps[@]}"

    # Os retângulos vêm dos controles renderizados; o contorno branco destaca o azul
    # quando o próprio controle já tem fundo ou borda azul.
    outlines=
    while read -r left top right bottom; do
        outlines+="roundrectangle $((left - 3)),$((top - 3)) $((right + 3)),$((bottom + 3)) 7,7 "
    done < "$shots/tour/$name.focus"

    magick "$shots/tour/$name.png" -fill none \
        -stroke white -strokewidth 6 -draw "$outlines" \
        -stroke '#1768BE' -strokewidth 3 -draw "$outlines" \
        -background '#162435' -gravity North -splice "0x$header" \
        -stroke none -fill '#62ACFF' -draw "rectangle 0,$((header - 4)),$(((step + 1) * width / ${#steps[@]} - 1)),$((header - 1))" \
        -gravity NorthWest -font Liberation-Sans-Bold -pointsize 32 -fill white -annotate +28+16 "$title" \
        -font Liberation-Sans -pointsize 22 -fill '#DCE7F3' -annotate +28+64 "$description" \
        -gravity NorthEast -font Liberation-Sans-Bold -pointsize 22 -fill '#A6CFFF' -annotate +28+24 "$progress" \
        -alpha remove -dither None -colors 256 "$work/$name.png"
    args+=(-delay "$delay" "$work/$name.png")
done

magick "${args[@]}" -loop 0 -layers Optimize "$work/extratag-tour.gif"
cp "$work/extratag-tour.gif" docs/extratag-tour.gif
cp "$shots/04-sugestoes.png" docs/screenshot-claro.png
cp "$shots/03-tema-escuro.png" docs/screenshot-escuro.png
ls -lh docs/extratag-tour.gif docs/screenshot-claro.png docs/screenshot-escuro.png
