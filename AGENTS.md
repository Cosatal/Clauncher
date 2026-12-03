# Clauncher — guide pour les agents IA

Launcher Windows (C# .NET 8 WinForms) qui installe et lance des builds publiées par le dépôt catalogue.
Format du catalogue, dossiers et règles de sécurité : `docs/SPEC.md` (à lire avant de toucher Catalog/Installer).

## Règle obligatoire

Après **toute** modification du code, lance `build.cmd` à la racine (PowerShell/cmd : `.\build.cmd` ; Git Bash : `cmd //c ".\\build.cmd"`).
Il exécute les tests puis reconstruit `dist/Launcher.exe`. Commite `dist/Launcher.exe` avec ton changement :
l'exe du dépôt doit toujours contenir les dernières modifications. Si les tests échouent, ne commite pas l'exe.

## Carte du code (`src/Launcher/`, namespace `Clauncher`)

| Fichier | Rôle |
|---|---|
| `Program.cs` | Point d'entrée : auto-mise à jour, puis `MainForm`. `--index <fichier>` = catalogue local, `--no-update`, `--play <id>` = lancer sans fenêtre. |
| `Core/Catalog.cs` | Télécharge / met en cache / valide `index.json` → `Entry` (`Recipe` + `Build`). |
| `Core/Config.cs` | `%LOCALAPPDATA%\Clauncher\config.json` (dossier du jeu, profils, commits approuvés). |
| `Core/Installer.cs` | Télécharge, vérifie le sha256, extrait, prépare ; états `NonInstalle / Installe / MiseAJour`. |
| `Core/Toolchain.cs` | Installe Build Tools VS + Rust pour les recettes compilées chez le joueur. |
| `Core/Commands.cs` | Remplace `{exe} {jeu} {cores} {build}` et calcule les variables d'environnement. |
| `Core/Runner.cs` | Lance le jeu, écrit le log dans `logs\` et y relève les fps (titre de la fenêtre du jeu). |
| `Core/Shortcut.cs` | Raccourci bureau « Jouer à X » (`--play <id>`). |
| `Core/Gpu.cs` | Noms des cartes graphiques (WMI) et compatibilité d'une recette. |
| `Core/Updater.cs` | Mise à jour du launcher lui-même. |
| `UI/Theme.cs` | Palette « Miami » + contrôles dessinés (`NeonButton`, `CardPanel`, `SearchBox`). **Garder ces couleurs.** |
| `UI/MainForm.cs` | Fenêtre principale : en-tête, filtres, cartes des builds. |
| `UI/LogsForm.cs` | Visionneuse des logs d'une build. |
| `UI/GraphicsSettingsForm.cs` | « Réglages graphiques… » : Series X/S, DLSS, Frame Generation (appliqués par `Runner.Play` pour Mandy et Darner). |
| `UI/DiskForm.cs` | Fenêtre « Espace disque » : sources, caches des recettes, logs, restes de builds. |

Tests xUnit : `tests/Launcher.Tests/` (`dotnet test tests/Launcher.Tests`). `catalog/` est un sous-module (dépôt `Cosatal/launcher-catalog`), ne pas le modifier ici.

Publier une version : augmenter `<Version>` dans `src/Launcher/Launcher.csproj`, `build.cmd`, puis `catalog\scripts\publish-launcher.ps1` (demande l'accord de l'utilisateur : c'est public).

## Conventions

- Textes de l'interface et commentaires en français.
- Pas de nouvelle dépendance NuGet sans raison forte.
- `bin/` et `obj/` ne sont pas versionnés.
