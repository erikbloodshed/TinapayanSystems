# 0016. The apps' icons are Bootstrap Icons

Accepted 2026-12-26, the owner: "can we use bootstrap icons", then "yes, switch to bootstrap icons and show me side by side".

## Why

The icons were Syncfusion's own, from the theme's icon font. It's made for Syncfusion's components, so it has little for a business's
records: suppliers and customers had the same picture, and so did orders, purchase orders and sales orders. Bootstrap Icons has over
2,000, with a truck, a cart, a receipt and a cake among them.

## Decision

- **Each `AppIcon` is drawn with one of [Bootstrap Icons](https://icons.getbootstrap.com)** (1.13.2, MIT). `AppIcons` names it, the one
  place to change one, and the screens go on naming an icon by what it stands for.
- **The font is in the repository**, in `Shared/src/Tinapayan.Shared.Components/wwwroot/bootstrap-icons/`: the package's
  `bootstrap-icons.min.css`, its `.woff2` and its licence, as they come. `base.css` imports it, so no app's page links it, and a PC with
  no internet draws it. A newer version is those files replaced; `AppIconsTests` fails on an icon it no longer has.
- **Syncfusion's components keep their own icons**: a picker's arrow, a calendar's button, a grid's sort mark. The window's caption
  buttons stay inline SVG.
- **This replaces one line of TinapayanRMS's ADR 0018 and of TinapayanMMS's ADR 0007**: the icons being Syncfusion's own, drawn by
  `SfIcon`.

## Consequences

- Two sets show together. Both are thin outlines, and what's Syncfusion's is mostly arrows.
- A setup is about 220 KB larger: the whole set, as a font cut down to the icons used would be made again for each new one.
- All four apps change together, TinapayanBMS among them, with none of its files touched.
