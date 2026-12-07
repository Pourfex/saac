# Logigram1Analysis

Offline Casper Dataset console for Logigram 1 Logic. Enables the **`Logigram1.GammaPath`** cycle FSM (nodes 1→2→3→C) **per (Battery, Person)**, checks AD-7 topic presence, discovers Battery Spawn→Finish scopes, and persists Battery+Person-scoped `Logigram1.State` / `Logigram1.Outcome` for PsiStudio scrub.

## Enableable unit

| Id | Role |
|----|------|
| `Logigram1.GammaPath` | Sole enableable unit. Required topics include `ObjectBound` + LeftWrist; RightWrist is optional. `M1-ModuleOut` / `M2-ModuleOut` are **not** in the topic bag. |

Legacy `Logigram1.FirstUnit` and `Logigram1.Node3` in `EnabledUnits` are **warned and ignored** (stderr). They do not run and do not contribute topics.

## Config

```json
{
  "StorePath": "path/to/Casper.pds",
  "EnabledUnits": [ "Logigram1.GammaPath" ],
  "OutputPath": null
}
```

## CLI

```
Logigram1Analysis --config <file.json> [--store <path.pds>] [--output-path <out.pds>] [--scrub-delay-sec <sec>]
```

`--store` overrides config `StorePath`. `--output-path` overrides config `OutputPath`. Same `EnabledUnits` retargets another Casper store by changing those paths only — no Logic code changes. Re-running the same target may replace that sibling; different PreTest / store identities do not overwrite each other by default.

There is **no** `--pretest`. PreTest isolation is owned by `scripts/Run-Logigram1.ps1` (`Write-PreTestSessionPds` + scoped `--store` / `--output-path`). Direct CLI users pass an already-scoped `.pds` and/or `--output-path`. Default output is a sibling `{inputName}.Logigram1Analysis.pds`. Same-as-input `--output-path` is refused. The input Casper store is never mutated.

`Run-Logigram1.ps1 -Steps Analysis` always passes `--store` and `--output-path`. Explicit non-`.081` `-PreTest` analyzes `Casper5.<PreTest>.pds` → `Casper5.<PreTest>.Logigram1Analysis.pds`. Default / `.081` / a sole non-`.081` session without explicit `-PreTest` (Decision B, same as DelayVideo/Open) stay unscoped `Casper5.pds` → `Casper5.Logigram1Analysis.pds`. Missing required Logic topics still fail loud (no `.081` fallback) — e.g. this Casper dump’s PreTest.054 lacks `ObjectBound` and gaze-orientation streams.

Stdout records `Session identity: path=… id=…` for the input store; the persisted analysis Dataset session name matches.

Substrate smoke accepts the PreTest.081 `WhisperStreaming` / `Audio_User_*` layout and the split per-user stores some PreTests use (`WhisperStreaming_Audio_User_N` / `Audio`). Empty audio still fails loud.

## Cycle (summary)

1. New `Module status` id (FANOUT_BOTH) → node 1 on PersonId 1 **and** 2, each with an independent 2s window.
2. Side-keyed door closed + Select/Validation in that person’s window → node 2, **that person resets, no Gamma**.
3. After that person’s unused window: door/hand + leave GeneratorArea on their side → node 3 → writer emits **Gamma (C)** with `PersonId`.

Persisted messages carry `PersonId` (1|2). Stream names stay `Logigram1.State` / `Logigram1.Outcome`.

See `Components/Logigram1.Logic/README.md` for topic payloads and derivation detail.
