# Éditeur de licences – interface graphique

Fenêtre WinForms (français) qui lance l'outil console `tools/licence` et affiche sa sortie.
Aucune logique de signature ici ; la clé privée n'est jamais lue ni affichée.

Lancement (depuis la racine du dépôt) :

    dotnet build tools/licence -c Release        # une fois, pour l'outil console
    dotnet run --project tools/licence-gui -c Release

L'interface utilise `tools/licence/bin/{Release,Debug}/net10.0/pressing-licence.exe` s'il existe, sinon
`dotnet run --project tools/licence`. Dossier des clés/registre : variable `PRESSING_LICENCE_EDITEUR_DIR`
(défaut `%APPDATA%\PressingEclat-Editeur`). Voir `docs/GUIDE-EDITEUR.md`.
