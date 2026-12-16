# The brand font pack: where each file comes from

Six OFL-1.1 families (see `OFL.txt`), taken from their Fontsource npm packages and cut with
fontTools. The script below rebuilds every file here byte for byte; the table gives each file's
source and sha256.

**Coverage.** Each face the brand sets type in ships three files, and each `@font-face` in
`../fuaran-brand.css` carries the matching `unicode-range`, so a browser fetches a file only for a
page that uses one of its characters:

- `-latin` is the first-paint core: U+0000-00BF (ASCII and the Latin-1 signs: £ ¥ ¢ § ° ± ×
  and so on), U+00D7, U+00F7, U+2000-206F (general punctuation), U+20AC, U+2122, U+2191, U+2193,
  U+2212, U+2215, U+FEFF, U+FFFD.
- `-latin1` is the rest of Fontsource's Latin subset: the accented letters U+00C0-00FF and
  U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329.
- `-latin-ext` is Fontsource's Latin Extended subset as published.

The faces only another design preset names (Source Serif 4, Inter, Space Grotesk) ship
Fontsource's Latin file whole, and Space Grotesk its Latin Extended too. Source Serif 4 and
Inter keep Latin alone, because with Latin Extended the pack would pass its 520 KB ceiling, and
Source Serif 4 is the `wght` cut without the `opsz` axis (the `opsz` cut is 252 KB for Latin
alone).

**Hinting.** IBM Plex Sans is cut unhinted (`--no-hinting`), as browsers on every current
platform render it, saving about 11% of its bytes. IBM Plex Mono and EB Garamond keep their
hinting, so code and the wordmark render as before this pack. IBM Plex Mono 400 and 500 are cut
from the files the pack already held (an earlier Fontsource 5.x release), so their glyphs are
unchanged.

**Budget.** 497,820 bytes in all (ceiling 520 KB = 532,480 bytes). Measured first paint in a
browser: the gallery home 109,756 bytes, an exhibit 87,676 bytes, the playground 109,756 bytes
(ceiling 130 KB).

**Tools.** fontTools 4.69.1 with brotli 1.2.1, in a throwaway virtual environment. The six
packages, by `npm pack`, with the sha256 of each tarball:

```
1882cc04f1cfcd841ac8be2c5662fe0ffbbd7fec8d46166155f5b4480091ea35 *fontsource-eb-garamond-5.3.1.tgz
e73bc289e7aa6fce40fd3b2fae6fe7e2d8c1d3398993eecbf2c7f4d7f45ce4a2 *fontsource-ibm-plex-mono-5.3.2.tgz
40a6a61c92e101996ac0b8de8146d864136ff91dc744e8715392e55ff8264718 *fontsource-variable-ibm-plex-sans-5.3.1.tgz
3f4591ec7f7cf1763ce7afb6dc8c4c351ae7c942f18ec344491acb231b27a409 *fontsource-variable-inter-5.3.2.tgz
6b6db345f62d6ea1fa123f170825cf59c1cfb581f385968cd0fe288de1cb3c65 *fontsource-variable-source-serif-4-5.3.2.tgz
8f21672d900221b9cdb50aeadbe1d8d29009c3008e66afae066fb49e69d98616 *fontsource-variable-space-grotesk-5.3.1.tgz
```

**Script** (Git Bash; run beside the six unpacked tarballs, with `PREV` naming a folder holding
the two IBM Plex Mono files the pack held before, `ibm-plex-mono-400-latin.woff2` and
`ibm-plex-mono-500-latin.woff2`, sha256 below as `core` sources):

```sh
#!/usr/bin/env bash
# Phase 3187 - the brand font pack, from the six Fontsource packages (npm pack, unpacked beside this file).
# Requires the throwaway venv: C:\Python314\python -m venv venv; venv/Scripts/pip install fonttools brotli
set -euo pipefail
cd "$(dirname "$0")"
OUT=${1:?output dir}
F=fonts
S=$F/fontsource-variable-ibm-plex-sans-5.3.1/package/files
M=$F/fontsource-ibm-plex-mono-5.3.2/package/files
G=$F/fontsource-eb-garamond-5.3.1/package/files
SS=$F/fontsource-variable-source-serif-4-5.3.2/package/files
I=$F/fontsource-variable-inter-5.3.2/package/files
SG=$F/fontsource-variable-space-grotesk-5.3.1/package/files
PREV=${PREV:?dir holding the pack files that pre-date this phase}
CORE='U+0000-00BF,U+00D7,U+00F7,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD'
REST='U+00C0-00D6,U+00D8-00F6,U+00F8-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329'
sub() { # in out unicodes [extra flags]
  venv/Scripts/pyftsubset "$1" --unicodes="$3" --layout-features='*' --name-IDs='*' --name-languages='*' --notdef-outline --flavor=woff2 --output-file="$2" "${@:4}"
}
mkdir -p "$OUT"
# IBM Plex Sans (variable wght, upright + italic): first-paint core, the rest of Latin-1, Latin Extended. Unhinted.
for st in normal italic; do
  sub $S/ibm-plex-sans-latin-wght-$st.woff2 "$OUT/ibm-plex-sans-wght-$st-latin.woff2" "$CORE" --no-hinting
  sub $S/ibm-plex-sans-latin-wght-$st.woff2 "$OUT/ibm-plex-sans-wght-$st-latin1.woff2" "$REST" --no-hinting
  sub $S/ibm-plex-sans-latin-ext-wght-$st.woff2 "$OUT/ibm-plex-sans-wght-$st-latin-ext.woff2" '*' --no-hinting
done
# IBM Plex Mono 400/500 (the files already in the pack, hinting kept so code renders as before) and 600.
for w in 400 500; do
  sub $PREV/ibm-plex-mono-$w-latin.woff2 "$OUT/ibm-plex-mono-$w-latin.woff2" "$CORE"
  sub $PREV/ibm-plex-mono-$w-latin.woff2 "$OUT/ibm-plex-mono-$w-latin1.woff2" "$REST"
done
sub $M/ibm-plex-mono-latin-600-normal.woff2 "$OUT/ibm-plex-mono-600-latin.woff2" "$CORE"
sub $M/ibm-plex-mono-latin-600-normal.woff2 "$OUT/ibm-plex-mono-600-latin1.woff2" "$REST"
for w in 400 500 600; do cp $M/ibm-plex-mono-latin-ext-$w-normal.woff2 "$OUT/ibm-plex-mono-$w-latin-ext.woff2"; done
# EB Garamond 500 italic (the wordmark): core + rest of Latin-1, hinting kept; Latin Extended as published.
sub $G/eb-garamond-latin-500-italic.woff2 "$OUT/eb-garamond-500-italic-latin.woff2" "$CORE"
sub $G/eb-garamond-latin-500-italic.woff2 "$OUT/eb-garamond-500-italic-latin1.woff2" "$REST"
cp $G/eb-garamond-latin-ext-500-italic.woff2 "$OUT/eb-garamond-500-italic-latin-ext.woff2"
# The three faces only another preset names: published Latin files (Space Grotesk also Latin Extended).
cp $SS/source-serif-4-latin-wght-normal.woff2 "$OUT/source-serif-4-wght-normal-latin.woff2"
cp $SS/source-serif-4-latin-wght-italic.woff2 "$OUT/source-serif-4-wght-italic-latin.woff2"
cp $I/inter-latin-wght-normal.woff2 "$OUT/inter-wght-normal-latin.woff2"
cp $SG/space-grotesk-latin-wght-normal.woff2 "$OUT/space-grotesk-wght-normal-latin.woff2"
cp $SG/space-grotesk-latin-ext-wght-normal.woff2 "$OUT/space-grotesk-wght-normal-latin-ext.woff2"
```

| File                                        | Bytes | Package                                               | Source file                                 | Cut    | sha256                                                             |
| ------------------------------------------- | ----- | ----------------------------------------------------- | ------------------------------------------- | ------ | ------------------------------------------------------------------ |
| `eb-garamond-500-italic-latin-ext.woff2`    | 49256 | `@fontsource/eb-garamond@5.3.1`                       | `eb-garamond-latin-ext-500-italic.woff2`    | copied | `5bf2d44c787568b727132eca24b10ecb5f176d8f01824dabdab83bf665dd3df2` |
| `eb-garamond-500-italic-latin.woff2`        | 22528 | `@fontsource/eb-garamond@5.3.1`                       | `eb-garamond-latin-500-italic.woff2`        | core   | `d3eea21b0764c57761b014c94b8414961cb74143d0fd1bacf97585627e68573f` |
| `eb-garamond-500-italic-latin1.woff2`       | 6424  | `@fontsource/eb-garamond@5.3.1`                       | `eb-garamond-latin-500-italic.woff2`        | rest   | `c9edfec35dd1a3c7d6b649fc25bb6d07181a622a5117224b538328f0426e8cd0` |
| `ibm-plex-mono-400-latin-ext.woff2`         | 13356 | `@fontsource/ibm-plex-mono@5.3.2`                     | `ibm-plex-mono-latin-ext-400-normal.woff2`  | copied | `7ba7a2b0f611cda114878d9412ed356481ee5232c7b188ac2fad4d01dd6c4263` |
| `ibm-plex-mono-400-latin.woff2`             | 11156 | `the pack file this phase found (sha256 08949f72...)` | `ibm-plex-mono-400-latin.woff2`             | core   | `e6c2d96540f4145a14d3cd71dcb008f1bef45820c8ee4fb6d2d6091f08372a81` |
| `ibm-plex-mono-400-latin1.woff2`            | 4912  | `the pack file this phase found (sha256 08949f72...)` | `ibm-plex-mono-400-latin.woff2`             | rest   | `86030e72272861ec75118a6c39cebd233e34a511bdd9fdc3e637aedbbb69ab34` |
| `ibm-plex-mono-500-latin-ext.woff2`         | 13400 | `@fontsource/ibm-plex-mono@5.3.2`                     | `ibm-plex-mono-latin-ext-500-normal.woff2`  | copied | `18f641271b1393a07e1cc09e3528b1abcf4eb7294b454c8a3561d1455abb12c6` |
| `ibm-plex-mono-500-latin.woff2`             | 11360 | `the pack file this phase found (sha256 01d28544...)` | `ibm-plex-mono-500-latin.woff2`             | core   | `ef545c786e8c0e2b3bb141d13496846f0a0ee7dec8b2383a97bd76fe4d502de1` |
| `ibm-plex-mono-500-latin1.woff2`            | 4940  | `the pack file this phase found (sha256 01d28544...)` | `ibm-plex-mono-500-latin.woff2`             | rest   | `00427c8e3d657b2ea8e7174ceb3e62e23e8cad22568a325ddf75852a1eacfe20` |
| `ibm-plex-mono-600-latin-ext.woff2`         | 14320 | `@fontsource/ibm-plex-mono@5.3.2`                     | `ibm-plex-mono-latin-ext-600-normal.woff2`  | copied | `9203938fd230cf46d99e63f962b78fcdbe42dddf0937b64c69cb2c693916dc10` |
| `ibm-plex-mono-600-latin.woff2`             | 12088 | `@fontsource/ibm-plex-mono@5.3.2`                     | `ibm-plex-mono-latin-600-normal.woff2`      | core   | `206c4f60bbd4b41b91962011df667f52d5786f49622b59c10e987cd9f5275378` |
| `ibm-plex-mono-600-latin1.woff2`            | 5764  | `@fontsource/ibm-plex-mono@5.3.2`                     | `ibm-plex-mono-latin-600-normal.woff2`      | rest   | `b3ecddef9f6005ade6d7762f7d2b00122e5bcab694b6ea18e0f3abb7c64e106f` |
| `ibm-plex-sans-wght-italic-latin-ext.woff2` | 27400 | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-ext-wght-italic.woff2` | all    | `bf566b9b100732fc702d0367fbdd750ce775becfd364b1313b8563bace1c206e` |
| `ibm-plex-sans-wght-italic-latin.woff2`     | 34168 | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-wght-italic.woff2`     | core   | `00aba4dc8091fcdf995a1c4acd82e3ddf6791d55f3cbbd5f6242054191ec31fd` |
| `ibm-plex-sans-wght-italic-latin1.woff2`    | 10396 | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-wght-italic.woff2`     | rest   | `14d17a6397773747662514fbf7baf6c5ccafb71a61947715a9edb9b8c4f62dd6` |
| `ibm-plex-sans-wght-normal-latin-ext.woff2` | 24720 | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-ext-wght-normal.woff2` | all    | `ff267530d77285ec15158f814649a71ff4e88f962e1f9197f1bb50079d062cdb` |
| `ibm-plex-sans-wght-normal-latin.woff2`     | 30544 | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-wght-normal.woff2`     | core   | `16d69750781c9c6f9dced1b82aedce8393be1ed06054cd350e0bf806f06922c0` |
| `ibm-plex-sans-wght-normal-latin1.woff2`    | 8980  | `@fontsource-variable/ibm-plex-sans@5.3.1`            | `ibm-plex-sans-latin-wght-normal.woff2`     | rest   | `5add617752303e55cd77f6777d1695ad996dae3ec76f93ed65447bebcf174aab` |
| `inter-wght-normal-latin.woff2`             | 48368 | `@fontsource-variable/inter@5.3.2`                    | `inter-latin-wght-normal.woff2`             | copied | `7607354f1c7c3affaa83d5efbc70b35528d5f4a9d2976f5537c21a5ffc9caa90` |
| `source-serif-4-wght-italic-latin.woff2`    | 51576 | `@fontsource-variable/source-serif-4@5.3.2`           | `source-serif-4-latin-wght-italic.woff2`    | copied | `b4f56ddc9873487f1c9a3ad5bbce31982fe89b951f57e4604f62b4c8a540fb19` |
| `source-serif-4-wght-normal-latin.woff2`    | 50936 | `@fontsource-variable/source-serif-4@5.3.2`           | `source-serif-4-latin-wght-normal.woff2`    | copied | `382475f38242c52d42a3e5ff8dc69b5d73f10d0d21e4550b5fe232984688779a` |
| `space-grotesk-wght-normal-latin-ext.woff2` | 18940 | `@fontsource-variable/space-grotesk@5.3.1`            | `space-grotesk-latin-ext-wght-normal.woff2` | copied | `952dddb45d2f96f71cbf3b7f510b24379afc3c89ea02fcf89d377b45d62c0166` |
| `space-grotesk-wght-normal-latin.woff2`     | 22288 | `@fontsource-variable/space-grotesk@5.3.1`            | `space-grotesk-latin-wght-normal.woff2`     | copied | `0640890476fc1198ab4de571fb658de443c4d85b66466ec09534a8737ab1ce9d` |

The two earlier IBM Plex Mono sources: `ibm-plex-mono-400-latin.woff2`
`08949f728dc52d528e69b1667d15c89a5686a4ee9a296ff90983985f99c380f7` and
`ibm-plex-mono-500-latin.woff2`
`01d285447409c8a588692162439a038b8cbd7871309ee20267b0d2d91c6e8e22`.
