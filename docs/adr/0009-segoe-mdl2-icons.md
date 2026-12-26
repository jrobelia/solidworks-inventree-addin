# Segoe MDL2 Assets as icon font

Segoe MDL2 Assets chosen as the icon font across all WPF windows. It ships with Windows 10/11 — no bundling, no NuGet package, no font file in Resources. Rendered as `FontFamily="Segoe MDL2 Assets"` TextBlocks inside Button StackPanels.

Rejected Material Symbols and Segoe Fluent Icons — MDL2 is the widest-supported option on Windows 10 installs without bundling.

Key glyphs: E713 settings gear, E896 load, E76C push →, E76B apply ←, E74E save, E711 cancel, E73E check, E703 refresh, E8B7 browse, E70F edit, E783 error.

## Amendment (#323): InvenTree category icons

Category icons in the Create Part tree are InvenTree data, not add-in chrome, so they are drawn from InvenTree's own icon set. MDL2 stays the icon font for everything else, including the horizontal folder (F12B) shown when a category has no usable icon. The upright folder (E8B7) reads as a blank page at tree size.

- `SwInventreeAddin/Resources/Tabler/` holds `tabler-icons.ttf` and `icons.json`, unmodified from InvenTree's `src/backend/InvenTree/InvenTree/static/tabler-icons/`. To pick up icons added by a newer InvenTree, replace both files together.
- Icons are drawn as shapes from the font's outlines, not as text: about a third sit on Arabic, combining or zero-width code points, which WPF text layout reshapes or hides.

Rejected: a WPF icon package (`MahApps.Metro.IconPacks` 6.2.1 has no Tabler set; the `TablerIcons` package targets .NET 8 only), and mapping icon names onto MDL2 glyphs, which would lose most icons.
