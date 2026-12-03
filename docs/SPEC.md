# Clauncher — spécification commune

Deux parties :
- `catalog/` = contenu du dépôt GitHub `Cosatal/launcher-catalog` (recettes + CI qui publie les builds).
- `src/Launcher/` = Launcher.exe (C# .NET 8 WinForms, un seul exe portable, reconstruit dans `dist/` par `build.cmd`). Tests dans `tests/Launcher.Tests/`.

Le dépôt catalogue est la SEULE source de téléchargement du launcher. Jamais de fichiers du jeu
(America.exe, données, cache de shaders) dans le dépôt, le CI ou les releases.

## 1. Recette : `catalog/recipes/<id>.json`

`<id>` = `<projet>-<variante>`, minuscules, `[a-z0-9-]+`, identique au nom du fichier.

```json
{
  "id": "victory-main",
  "name": "VIctory (main)",
  "project": "VIctory",
  "description": "Build de référence.",
  "source": { "repo": "owner/VIctory", "ref": "main" },
  "license": "GPL-3.0",
  "get": { "releaseAsset": "victory-*.zip", "exe": "victory.exe" },
  "prepare": ["{exe} translate \"{jeu}\" --warm all --jobs {cores}"],
  "launch": "{exe} run \"{jeu}\\America.exe\" --execute",
  "profiles": {
    "recommandé": { "VICTORY_PROFILE": "fast" },
    "qualité":    { "VICTORY_PROFILE": "quality" }
  },
  "variants": [
    { "gpu": ["AMD", "Radeon"], "env": { "VICTORY_SHADER_OPT": "59" } }
  ],
  "display": { "testedGpu": "RTX 3070", "fps": 144, "screenshots": ["https://…png"] }
}
```

Champs :
- obligatoires : `id`, `name`, `project`, `source.repo` (`owner/repo`), `source.ref`, `license`, `get.exe`, `launch`, `profiles` (au moins 1 ; le PREMIER est le profil recommandé).
- `get` : soit `releaseAsset` (motif glob du nom d'un asset de release amont : zip, ou l'exe lui-même), soit `build` :
  `{ "command": "cargo build --release --locked", "output": "target\\release\\victory.exe" }`.
  Avec `releaseAsset`, `source.ref` est le tag de la release amont, ou `"latest"` : le CI prend alors à chaque passage
  la dernière release amont hors prerelease et brouillon, puis son commit (rien n'est republié si `<id>-<commit7>` existe).
  `"latest"` est refusé avec `build`. L'index contient la recette telle quelle (`ref: "latest"`) et la build résolue.
  `get.exe` = nom de l'exe à la racine du zip publié.
  Avec `build`, le CI publie la SOURCE au commit exact (pas d'exe) et c'est le launcher qui compile chez le joueur
  (voir §4) ; `command` est lancée par `cmd /c` à la racine de la source.
- optionnels : `description`, `prepare` (liste, défaut []), `variants` (défaut []), `display` (`fps` nombre, défaut 0), `gpu` (motifs de carte visée, ex. `["AMD", "Radeon"]` : badge « Compatible / Pas prévue pour ta carte » ; absent = toutes cartes).
  `caches` (dossiers que l'émulateur remplit, ex. `["%LOCALAPPDATA%\\leonida\\cache"]` : la fenêtre « Espace disque » du launcher propose de les vider ; uniquement `%LOCALAPPDATA%\<dossier>\<sous-dossier>`, jamais `Clauncher`, `Microsoft`, `Temp`, `Packages`).
- `license` : identifiant SPDX. Le CI refuse si la licence n'est pas dans la liste autorisée
  (MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, MPL-2.0, GPL-2.0, GPL-3.0, LGPL-2.1, LGPL-3.0, AGPL-3.0, Zlib, Unlicense ;
  suffixes `-only`/`-or-later` acceptés) ou si la source ne contient aucun fichier `LICENSE*`/`COPYING*`.

Variables dans `prepare` et `launch` (remplacées par le launcher) :
- `{exe}` → chemin complet de l'exe de la build, entre guillemets si besoin (`"C:\…\victory.exe"`).
- `{jeu}` → dossier du jeu choisi par l'utilisateur (sans guillemets ; la recette les met).
- `{cores}` → `Environment.ProcessorCount`.
- `{build}` → dossier de la build installée.
Le premier jeton de la commande (après remplacement) est le programme, le reste ses arguments.

Variables d'environnement au lancement = profil choisi, puis surchargées par chaque variante dont un
des motifs `gpu` apparaît (sans casse) dans le nom d'une carte graphique (Win32_VideoController.Name).

## 2. Releases du catalogue (produites par le CI)

- Une release par build : tag `<id>-<commit7>` (commit source sur 7 caractères).
- Asset : `<id>-<commit7>.zip` contenant UNIQUEMENT : l'exe `get.exe` (à la racine), son `.pdb` s'il existe,
  les fichiers de licence de la source (`LICENSE*`, `COPYING*`), et `SOURCE.txt`
  (`https://github.com/<repo>`, ref, commit complet, licence).
  Exception : si `releaseAsset` est un zip, tout le dossier qui contient `get.exe` dans ce zip est repris
  (DLL, scripts, sous-dossiers), mais le CI refuse tout fichier du jeu (`America.exe`, `game_scarlett_master.exe`,
  `MicrosoftGame.Config`, `*.rpf`, `*.xvd`, `*.xvc`).
  Recette `build` : le zip contient toute la source au commit (sans `.git`) + `SOURCE.txt`, avec le même refus des fichiers du jeu.
- Le corps de la release contient `sha256: <hex>` et `commit: <sha40>`.
- Release spéciale tag `index` avec l'asset `index.json` (remplacé à chaque passage du CI).

## 3. `index.json`

URL fixe lue par le launcher :
`https://github.com/Cosatal/launcher-catalog/releases/download/index/index.json`
(pas l'API → pas de limite des 60 requêtes/heure ; le launcher le met quand même en cache).

```json
{
  "version": 1,
  "generated": "2026-12-02T03:00:00Z",
  "builds": [
    {
      "recipe": { …contenu complet de la recette… },
      "build": {
        "tag": "victory-main-1a2b3c4",
        "url": "https://github.com/Cosatal/launcher-catalog/releases/download/victory-main-1a2b3c4/victory-main-1a2b3c4.zip",
        "sha256": "<64 hex minuscules>",
        "commit": "<40 hex>",
        "date": "2026-12-02T03:00:00Z",
        "size": 12345678
      }
    }
  ]
}
```

Une recette pas encore construite n'apparaît pas. Si une compilation échoue, l'entrée précédente est gardée.

## 4. Launcher — dossiers

`%LOCALAPPDATA%\Clauncher\` :
- `config.json` : `{ "gameDir": "D:\\Jeux\\America", "profiles": { "<id>": "<profil>" }, "approved": { "<id>": "<commit>" }, "graphics": { "<id>": { "console": "series-s", "dlss": "quality", "frameGeneration": 2 } } }`
- `index-cache.json` (+ date de dernière lecture : relire au plus une fois par heure, sinon cache ; cache si réseau KO)
- `builds\<id>-<commit7>\` (build installée ; `.prepared` écrit quand la préparation a réussi)
- `sources\<id>\` (recette `build` : source compilée ici ; `target\` gardé entre deux mises à jour)
- `logs\<id>-<yyyyMMdd-HHmmss>.txt` (log d'une partie : première ligne `Recette : <id>` ; toutes les 5 s le launcher y ajoute `[Clauncher] fps <n>`,
  lu dans le titre de la fenêtre du jeu ; la carte affiche la médiane de la dernière partie)

Recette `build`, à la première installation : le launcher installe s'il manque les Build Tools Visual Studio
(charge de travail C++, demande l'accord administrateur) et Rust (rustup, profil minimal), depuis leurs sites officiels.
Puis il lance `get.build.command`, copie `get.build.output` sous le nom `get.exe` dans `builds\<id>-<commit7>\`
avec les licences et `SOURCE.txt`, et enchaîne sur `prepare`.

`Launcher.exe --play <id>` (raccourci bureau créé par le menu « … ») lance la build installée sans fenêtre et attend la fin du
jeu ; si elle n'est pas installée, est à mettre à jour ou si son commit n'a pas encore été accepté, la fenêtre s'ouvre.
