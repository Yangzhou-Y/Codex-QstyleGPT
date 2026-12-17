# 星羽形象素材

1.16.1 使用内置 image_gen，以[经典雾羽](plugins/mist-quota/assets/body.png) 为描边参考，对照[粗描边星羽](plugins/mist-quota/assets/stardust-bold.png) 和[细描边试稿](plugins/mist-quota/assets/stardust-classic.png) 调整线条。启动时，[Reaction.cs](src/Reaction.cs) 将[底稿](plugins/mist-quota/assets/stardust-match.png) 和 [50% 不透明度的描边层](plugins/mist-quota/assets/stardust-calibrated.png) 合成为一张 512 像素的透明图。这样可以微调线宽，挥翅和换装时直接使用合成结果。

两套形象共用相同的翅膀轮廓线宽和翼骨线宽。切换时的星光、光圈和造型过渡由 [Looks.cs](src/Looks.cs) 实时绘制。

## 最终描边层提示词

```text
This is a tiny, precise ink calibration of the mint star chibi in image 1. Keep the exact illustration, shape, expression, size, palette, outlines, simple forms and spacing of image 1. The other image, image 2, is the line thickness and soft ink texture reference. Match the contour width on the girl's horns, forelock, tips of hair and jaw, and natural dark brown-plum ink from the reference. The contour on image 1 currently measures very slightly too fine compared to image 2. Make the dark outline just 15 percent wider on image 1, from 15 to 17 pixels at this resolution. Aim for the same thickness as the girl with her hand at her chin, do not make bolder than that. Keep the lighter lilac interior strokes and highlight strokes, green star, planet jewelry, dragon tail and soft white and lavender coloring of the first character as is, exactly. Preserve the original image 1 arms down pose and chibi face. No raised hand, no added details, no wings. Identical waist crop, no white sticker border or shadow, no text. Return one transparent PNG of the mint-star girl on a square canvas. Background must remain entirely transparent.
```

## 底稿线宽匹配提示词

```text
Precise style calibration. Produce ONE transparent square chibi character portrait of the mint-star girl exactly as in images 1 and 2, identical geometry and all the same colors. Image 1 and 2 are the same drawing in two line thicknesses. Choose the MIDDLE thickness, halfway between the fine 14 pixel outline on Image 1 and the very heavy 27 pixel outline on Image 2. Image 3 (original girl with her hand up) is the ideal line weight reference only, the EXACT line weight to match, about 19 to 20 pixels wide at 1254px, around 1.55% of the width for outer contours. Use that same gently textured dark charcoal-plum hand-drawn ink on outline of horns, hair, dress and tail. Keep interior lines a little finer, preserve bold lashes, no extra detail. Identical pose, silhouette and crop to Image 1, green star at the collar, pendant at waist, arms down, no wings, no hand at chin, transparent background. Do not change shapes, expression, features, placement, hair, colors or scale. Single character sprite. No text, no sticker border, no ground, no shadow.
```

## 细描边试稿提示词

```text
Precise line weight correction on Image 1 only (the front-facing chibi wearing a mint star brooch). Image 2 (original Wuyu with hand near chin) is strictly a reference for ink stroke weight and texture. Return only Image 1 with outlines adjusted to visually match Image 2. Thin the heavy dark plum outer contour on Image 1 by about 28 percent: target the medium-weight dark ink lines in Image 2, especially horns, curl, hair outline, ears and tail. Match its slightly soft hand-drawn edge, narrower gently tapering strokes inside, and the same dark muted plum brown ink. Do not make the linework very thin or brittle. Keep the face, half-closed purple eyes, eyebrows, cheeks, pale lilac hair, horn stripes, white flower, two pointed ears, clothing, two mint green stars, cape, planet pendant, lavender striped dragon tail, white highlights and all colors identical to Image 1. Keep the same pose with arms down and the same simple shapes and proportions, no new details, no added hand near chin, no wings. Keep exact placement in a square frame and same crop. Preserve true transparent alpha, no background, border, shadows or lettering.
```

## 粗描边版生成提示词

```text
Image 1 (Stardust, with mint green stars) is the only edit target. Image 2 (the classic form with hand at chin) is ONLY the visual style guide. Redraw the first character as the matching alternate costume sprite in exactly the same very simple bold chibi sticker illustration series as image 2. One square sprite with true transparent background. Keep image 1's straight upright front-facing pose with arms down, both pointed ears, long wavy pale lilac hair, curled striped horns and single ahoge, sleepy half-lidded violet eyes, tiny mouth, white knotted flower and tassel, striped lilac dragon tail curled up on viewer's right, mint star brooch, short pale cape with mint edging and ringed planet pendant at waist. She has NO wings in this asset; the app draws the wings separately. Preserve the exact layout, relative proportions, eye line, waist crop and framing of image 1; center of the green brooch near 51% x and 61% y. Do NOT copy the pose, raised hand or costume from image 2.
Change the drawing style emphatically: broad smooth continuous almost-black ink contour lines with rounded ends about twice the weight of image 1, as bold as image 2, soft dark charcoal-plum black. Radically simplify the small details for readability at 150 pixels. Group hair into a few broad soft locks, broad flat cel shading, soft white highlights, very minimal pastel lavender shadows on white. Use the simple round pink blush marks and eyelids from image 2. Simplify the tail scales into a few broad pale lilac bands, minimize the costume pleats and belt detail. Keep the mint stars as focal accents. No scratchy thin or broken sketch lines, intricate hatching, textured noise, thin strands, or busy ornament. Same crop with both horn tips, all of the hair and tail within the frame; almost edge to edge with small transparent safety margin as image 2. No sticker border, background, glow, shadow, text or extra elements.
```

## 第一版透明底图的生成提示词

```text
Edit target: the provided square illustration of 雾羽. Create a transparent body sprite for a Windows desktop pet. Precisely cut out the existing artwork onto true transparent alpha. Remove only the two small outer purple bat wings extending from behind her hair at shoulder level (those wings will be rendered separately in the app), filling tiny exposed gaps in the flowing hair naturally. KEEP the short scalloped mint-trimmed cape in FRONT of her shoulders, the small wing-shaped white feather collar, the full checkered pale lavender dragon tail on the viewer's right, belt with ringed star pendant, mint green star brooch, white clothing and white highlights, both horns, forelock, flowers and all hair strands exactly. Preserve the original pixels and extremely pale lavender pencil watercolor texture, dark broken ink strokes, flat sleepy half-closed violet eyes, blush and tiny dot mouth. No redesign, no new detail or recoloring, no added outlines, no thick sticker border, no drop shadow, no background. Keep the full original 1:1 square framing, nearly edge to edge and identical crop at the waist, with both horn tips, curls and tail tip fully in frame. No text, no additional elements.
```
