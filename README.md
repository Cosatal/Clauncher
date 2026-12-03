# Clauncher

Launcher Windows : choisis une build, installe-la, joue. Les builds viennent uniquement du dépôt catalogue `Cosatal/launcher-catalog`.

**Utiliser** : lancer `dist/Launcher.exe` (exe unique, aucune installation).

**Compiler** : `build.cmd` (tests + reconstruction de `dist/Launcher.exe`). Prérequis : SDK .NET 8.

```
build.cmd            tests + exe          →  dist/Launcher.exe
src/Launcher/        code du launcher
  Program.cs         point d'entrée
  Core/              logique : catalogue, installation, lancement, mise à jour
  UI/                fenêtres et thème
tests/Launcher.Tests/  tests xUnit
docs/SPEC.md         format du catalogue et règles
catalog/             sous-module : dépôt catalogue
```

Détail fichier par fichier : `AGENTS.md`.
