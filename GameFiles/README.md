# GameFiles

`GameFiles/ARENA2` is a git submodule containing ProjectN's generated map data
and custom ARENA2 overrides.

A clean clone does **not** contain the original Daggerfall game files. After
cloning:

```bash
git submodule update --init --recursive
```

Copy the missing base files from a legitimate Daggerfall installation into:

```text
GameFiles/ARENA2
```

Do **not** overwrite the ProjectN files that are already present, especially:

```text
Maps/
TAMRIEL2.IMG
TMAP00I0.IMG
```

Safest method: copy only files that do not already exist, or use a merge that
preserves the existing ProjectN files.

Then ensure the Daggerfall path points at:

```text
<repository>/GameFiles
```

The game reads `GameFiles/ARENA2` as its ARENA2 directory.
