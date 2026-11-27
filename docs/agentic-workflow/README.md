# Agentic Workflow Artifacts

This folder holds the spec-driven pipeline artifacts produced by the `workflow-provip` skills
(see the `using-workflow-provip` skill for the full pipeline).

```
specs/          <- to-spec        (what + business rules, BR-ID / NFR-ID)
tech-designs/   <- to-tech-design (how, incl. UI design section)
plans/          <- to-plan        (task breakdown executed by exec-plan)
```

## `<doc-id>`

Every artifact for one feature shares the same file stem: `yyyy-MM-dd-<feature-slug>.md`.

- The date is the **feature inception date** — set once, when `to-spec` creates the spec.
- No JIRA/ticket id in the name. Later skills reuse the spec's exact stem.

## Lifecycle

`status: draft -> ready` in each file's front matter.

- The AI always writes `draft`.
- **Only the user promotes a file to `ready`.**
- Only the spec additionally gets `completed` (set at `verify-done`, user confirms).
- Editing an artifact after it is `ready` downgrades it **and everything downstream** back to
  `draft`; the pipeline is then replayed forward.

## Readiness gate

`exec-plan` runs only when **all three** files exist for the doc-id
(`specs/`, `tech-designs/`, `plans/`) **and all three are `ready`**. Small features may have thin
documents, but no file may be missing.
