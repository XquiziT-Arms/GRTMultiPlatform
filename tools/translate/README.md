# Machine translations of GMP's texts

Used for the Spanish first translations (es, es-419); reuse for the next language.

- `glossary-es.md`: the brief each translating agent got: hard rules (placeholders, `;` `|` `[ ]` counts, GRT's
  alert format, `&` shortcuts, Doku markup, structured lists, names and units kept) and the reloading glossary for both
  Spanish versions. For another language, copy it and swap the glossary table and the variants.
- `chunks.py`: splits the English into chunks for the agents and merges their output back, one code at a time.
- `check.py`: checks one chunk of output against the English (placeholders, marks, alert format); exit 1 on an error.
- `locale-texts/`: writes the shipped files with GMP's own LocaleFile (`%` escapes, layout, nothing marked checked).
  Never parse a .locale with a plain XML reader: values keep `%` as `%25`.

## A new language

`L` = `dotnet run --project tools/translate/locale-texts --` (after `. tools/dotnet-env.sh`); `W` = a scratch folder.

1. `$L english src/Grt.App/Translations/translated-from.json W/english.json`: every text of ours, by GMP id (1535 at
   0.1.263).
2. `python3 -I tools/translate/chunks.py split W/english.json 6 W`: one agent per chunk, each given the brief.
   Output `W/chunk-N.out.json` = `{id: {code: text}}`, one or more codes.
3. `python3 -I tools/translate/check.py W/chunk-N.json W/chunk-N.out.json <code>...`: fix until no errors; read the
   warnings.
4. `python3 -I tools/translate/chunks.py merge W/english.json W <code> W/texts-<code>.json`, once per code; harmonise
   terms across chunks here.
5. `$L write src/Grt.App/Translations/gmp.<code>.locale <code> W/texts-<code>.json`. View ▸ Language picks up every
   shipped file by itself; check the code's own name in src/Grt.Core/LanguageNames.cs, add the code to
   ShippedTranslationsTests' list of shipped languages and to LANGUAGES in packaging/grtmultiplatform/check_zip.py, and run the App and Core tests.

## A new text of ours

Add it to Strings.resx and `translated-from.json` (by its GMP id, `GMP_<prefix>.k<rest>`; see GmpTexts.Id), then
put a first translation in every shipped file:
`$L add src/Grt.App/Translations/gmp.<code>.locale <code> <GMP id> <text> [<GMP id> <text> ...]`.
Texts someone has checked are kept.
