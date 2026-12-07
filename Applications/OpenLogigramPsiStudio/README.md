# OpenLogigramPsiStudio

Mini launcher: merges **Casper** (video/audio/Server) + **Logigram1Analysis** [+ optional GazeHits / PostProcess] into one Dataset session, selects the **Logigram** PsiStudio layout, and starts PsiStudio.

Does **not** copy video or mutate `Casper5.pds` — only writes a sibling **`Casper5.WithLogigram1.pds`** catalog (never session-scoped; a non-`.081` Open overwrites the previous combined file).

## Quick start

From `saac/`:

```powershell
.\scripts\Open-LogigramPsiStudio.ps1
.\scripts\Open-LogigramPsiStudio.ps1 -PreTest PreTest.054 -NoLaunch
```

Or:

```powershell
dotnet build Applications/OpenLogigramPsiStudio/OpenLogigramPsiStudio.csproj -c Debug -p:Platform=x64
.\build\bin\OpenLogigramPsiStudio\x64\Debug\OpenLogigramPsiStudio.exe --pretest PreTest.054 --no-launch
```

## Options

| Flag | Default |
|------|---------|
| `--casper <path.pds>` | `…\Ressources\Casper81\Casper5\Casper5.pds` |
| `--pretest` / `--session <PreTest.NNN>` | Decision B (prefer `PreTest.081`, else sole session). Explicit non-`.081` scopes sibling analysis/GazeHits/PostProcess defaults; omitted / `PreTest.081` stay unscoped `Casper5.*`. Unknown session fails loud (no `.081` fallback). |
| `--analysis <path.pds\|storeDir>` | Sibling `Casper5.Logigram1Analysis.pds` / folder (or `Casper5.<PreTest>.Logigram1Analysis.pds` when `--pretest` is explicit non-`.081`). **Required** — missing path fails naming `--analysis`. |
| `--gaze-hits <path\|storeDir>` | Sibling `Casper5.Spike42GazeHits` (scoped when explicit non-`.081`). **Optional** — omitted with `(none — run …)` when the store is absent. |
| `--post-process <path\|storeDir>` | Sibling `Casper5.PostProcess` (scoped when explicit non-`.081`). **Optional** — omitted with `(none — run …)` when the store is absent. |
| `--write-session-pds <path.pds>` | Write a single-session Casper catalog (must be a **distinct** path from `--casper`; same-path is refused). Used by `Run-Logigram1.ps1 -Steps Analysis` for explicit non-`.081` `-PreTest` (`Casper5.<PreTest>.pds`); input Casper is unchanged. Unknown session fails loud (no `.081` fallback). |
| `--psi-studio <exe>` | Fork build under `Dev\psi\…\Microsoft.Psi.PsiStudio.exe` |
| `--layout <name>` | `Logigram` (`Documents\PsiStudio\Layouts\Logigram.plo`) |
| `--no-launch` | Only write the combined `.pds` |

The thin wrapper `scripts/Open-LogigramPsiStudio.ps1` forwards `-PreTest`/`-Session` into `Run-Logigram1.ps1 -Steps Open`.

Save the **Logigram** layout once in PsiStudio (Layouts → save as `Logigram`) if the `.plo` is missing.

The launcher sets PsiStudio’s working directory to its own `bin` folder so built-in plugins (`Microsoft.Psi.Visualization.Windows.dll`, etc.) load. Launching PsiStudio with cwd under `saac/` makes those assemblies miss and right-click **Visualize** crash (`NullReferenceException` in `InsertCustomAdapters`).
