# Spanish translation of GMP: brief and glossary

GMP (GRTMultiPlatform) is a cross-platform rewrite of GRT (Gordon's Reloading Tool), a free internal-ballistics
program for ammunition reloaders (rifle and handgun). You translate its user-interface texts into TWO variants:

- **es-419**: neutral Latin American Spanish (the first tester is a Cuban speaker; avoid Mexico-only or
  Argentina-only words; no voseo).
- **es**: Spain's Spanish (castellano peninsular).

Both address the user as **usted** (formal), e.g. "Seleccione", "Guarde". Never vosotros. Most texts will be the
same in both variants; differ only where Spain and Latin America really say it differently (list below).
Translate meaning naturally, the way a Spanish-speaking reloader would write the program, not word for word.
These are first machine translations that native speakers will check, so be accurate and plain.

## Hard rules (the checker enforces most of them)

1. Keep every `{...}` placeholder exactly as written (`{0}`, `{count}`, `{fname}`), same set.
2. Same number of `{ } ; | [ ]` characters and the same number of line breaks (`\n`) as the English.
   `;` and `|` and `[...]` are separators in GRT's formats. If the English sentence has a `;` mid-text, keep exactly
   one `;` there (don't add or drop any; use a comma or period elsewhere instead of a new `;`).
3. Alerts look like `[2][Title][Message|more][Question][  &Yes  ][&No][][false;Do not show this again]`: translate
   the text inside the brackets, keep the brackets, the leading number, empty `[]`, `false;` and the padding spaces
   inside buttons as in the English.
4. `&` marks the shortcut letter in GRT texts (`&Yes`, `  &Cancel  `); keep exactly as many `&` as the English, put
   it before a letter of the Spanish word (`&Sí`, `&Cancelar`, `&Aceptar`). `&&` is a literal `&`.
5. Keep markup as is, translating only the words: `**bold**`, `//italic//`, `__underline__`, `!!highlight!!`,
   `==heading==` … `======heading======`, `----` lines, `{{image...}}`, `[[link|text]]` (translate only the text after
   `|` in links, never the target), `\\` line breaks. Same count of each marker as the English.
6. Structured lists like `0:icn_bullet_type_jacketed_a:Standard:Regular jacketed bullet…;` : keep the number and the
   `icn_…` icon name; translate the name and the description; keep every `:` and `;`.
7. Keep unchanged: GRT, GMP, GRTMultiPlatform, Gordon's Reloading Tool, Gordons Reloading Channel, QuickLOAD, QL,
   ShotMarker, LabRadar, Garmin, Xero, Athlon, Discord, XquiziT Arms, Charlie, file names and extensions
   (`.grtload`, `.locale`), URLs, keyboard keys (Ctrl, Cmd, Shift, Enter), unit symbols (gr, gn, g, mm, in, m/s,
   fps, ft, yd, m, bar, psi, kpsi, MPa, J, ft-lbs, °C, °F), abbreviations that are field codes (BC, G1, G7, COAL,
   OAL, CBTO, Pmax, ES, SD, BNP1, OBT, a0, a1, Ba, Bp, Z1, Z2...). You may add a Spanish explanation next to an
   abbreviation only where the English spells it out.
8. Numbers: keep exactly as in the English (keep decimal points; don't convert units or values).
9. Keep leading/trailing spaces, trailing `:`, `..` and `…` exactly as in the English. GRT menu items end in `..`
   (two dots), keep two dots.
10. An empty-looking or code-only text (e.g. a format like `{0} / {1}`, a single symbol, a product name) stays as is.
11. "© Gordons Reloading Channel, used with permission" → "© Gordons Reloading Channel, usado con permiso".

## Glossary (es-419 / es; one form = both)

| English | es-419 | es |
|---|---|---|
| reloading / handloading | recarga | recarga |
| load (a recipe), load data | carga, datos de recarga | carga, datos de recarga |
| charge, powder charge | carga, carga de pólvora | |
| propellant, powder | pólvora (propelente only where English contrasts them) | |
| bullet, projectile | proyectil | proyectil |
| cartridge | cartucho | |
| case, cartridge case, brass | vaina | vaina |
| case volume / capacity | volumen de la vaina / capacidad de la vaina | |
| primer | fulminante | pistón |
| caliber | calibre | |
| barrel | cañón | |
| barrel length | longitud del cañón | |
| bore | ánima | |
| groove / land | estría / campo | |
| twist (rate) | paso de estría | |
| throat / freebore / leade | garganta / freebore / leade | |
| seating depth | profundidad de asentamiento | |
| bullet jump | salto del proyectil | |
| neck / shoulder / body / rim / base | cuello / hombro / cuerpo / pestaña / base | |
| headspace | headspace | |
| die (reloading) | matriz | |
| trim length | longitud de recorte | |
| muzzle velocity | velocidad en boca | |
| muzzle | boca | |
| pressure, maximum pressure | presión, presión máxima | |
| burn rate, burning rate | velocidad de combustión | |
| ballistic coefficient | coeficiente balístico | |
| chronograph | cronógrafo | |
| shot, string (of shots) | disparo, serie (de disparos) | |
| group (on target) | agrupación | |
| target | blanco | |
| recoil | retroceso | |
| rifle / handgun / pistol / revolver | rifle / arma corta / pistola / revólver | |
| simulation | simulación | |
| temperature coefficient | coeficiente de temperatura | |
| gas leakage | fuga de gases | |
| friction | fricción | |
| weight | peso | |
| grain (unit, the word) | grano(s) | |
| database / user database | base de datos / base de datos del usuario | |
| gallery | galería | |
| report | informe | |
| chart, graph | gráfico | |
| settings / preferences | configuración / preferencias | |
| file / folder | archivo / carpeta | archivo / carpeta |
| computer | computadora | ordenador |
| mobile phone | celular | móvil |
| enter (a value) | ingrese | introduzca |
| click | haga clic | haga clic |
| select / choose | seleccione / elija | |
| File / Edit / View / Tools / Window / Help (menus) | Archivo / Edición / Ver / Herramientas / Ventana / Ayuda | |
| Open / Save / Save As / Close / Quit | Abrir / Guardar / Guardar como / Cerrar / Salir | |
| OK / Cancel / Yes / No / Back / Apply | Aceptar / Cancelar / Sí / No / Atrás / Aplicar | |
| Delete / Remove / Add / New / Edit | Eliminar / Quitar / Añadir / Nuevo / Editar | Eliminar / Quitar / Añadir / Nuevo / Editar |
| Copy / Paste / Cut / Undo / Redo | Copiar / Pegar / Cortar / Deshacer / Rehacer | |
| Find / Replace | Buscar / Reemplazar | |
| Print | Imprimir | |
| import / export | importar / exportar | |
| update (software) | actualización / actualizar | |
| language | idioma | |
| translation | traducción | |
| warning / attention / important note | advertencia / atención / nota importante | |
| error | error | |
| Do not show this again | No volver a mostrar | |
| version | versión | |

## Output

Write a JSON object to the output file named in your task: every id of your chunk, each with both variants:

```json
{
  "App.kcmUndo": {"es-419": "Deshacer", "es": "Deshacer"},
  ...
}
```

Valid JSON: escape `"` as `\"`, line breaks as `\n`, backslashes as `\\`. Then run the checker (command in your task)
and fix every ERROR it prints; look at WARN lines and fix them unless the English really needs it.
