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

## Install the analysis layout pack

The committed [`Layouts/Logigram.plo`](../../Layouts/Logigram.plo) contains exactly two live surfaces:

- one **Logigram Graph** bound to `Logigram1Analysis` / `Logigram1.State`, with the in-panel Battery picker in `auto` mode;
- one **Event Feed** bound to `Server` / `Module status`, with companion `M1-Validation` and `M2-Validation` subscriptions.

Before launching PsiStudio, add this plugin under **Settings → Additional Assemblies** and restart PsiStudio:

```text
<saac>\build\bin\Components\Visualizations\x64\Debug\net48\Visualizations.dll
```

Install the pack from the `saac` root:

```powershell
$layouts = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PsiStudio\Layouts'
New-Item -ItemType Directory -Force $layouts | Out-Null
Copy-Item .\Layouts\Logigram.plo (Join-Path $layouts 'Logigram.plo') -Force
```

The expected installed path is the current user's full
`Documents\PsiStudio\Layouts\Logigram.plo` path. `Open`, `Run-Logigram1.ps1 -Layout`,
and `Open-LogigramPsiStudio.exe --layout` all select the requested name through
PsiStudio's `MostRecentlyUsedLayoutName`. If the corresponding `.plo` is absent, the launcher
prints its full expected path and leaves PsiStudio on its last layout; it does not claim success.

### Save-once fallback

If the installed file is missing or you intentionally maintain a customized layout:

1. Load `Visualizations.dll` through **Additional Assemblies** and restart PsiStudio.
2. Add **one** `Logigram Graph` from `Logigram1Analysis` / `Logigram1.State`; leave **Follow Cursor Battery** enabled. Do not create per-Battery Graph tiles.
3. Add **one** `Event Feed` from `Server` / `Module status`; it discovers `M1-Validation` and `M2-Validation`.
4. Choose **Layouts → Save As**, using `Logigram` (or the same custom name passed to `-Layout` / `--layout`).

The launcher sets PsiStudio’s working directory to its own `bin` folder so built-in plugins (`Microsoft.Psi.Visualization.Windows.dll`, etc.) load. Launching PsiStudio with cwd under `saac/` makes those assemblies miss and right-click **Visualize** crash (`NullReferenceException` in `InsertCustomAdapters`).
