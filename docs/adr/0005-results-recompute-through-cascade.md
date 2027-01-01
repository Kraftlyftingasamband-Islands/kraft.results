---
reaches: hidden-invariant
---
# 0005. Results recompute only through the participation result cascade

**Date:** 2026-12-14
**Status:** Accepted

## Context
Totals, disqualification, places, team points and record slots depend on attempts, body weight, age category, the meet's category, date, equipment, record flags and publication (`PublishedResults`), the athlete's date of birth, country, gender and bans. Five handlers recomputed different subsets in different orders; some inputs (age category, meet and athlete fields) triggered nothing. No compiler, analyzer or test enumerates the edit paths, so a new path that changes an input without recomputing breaks results silently.

## Decision
Each aggregate raises a domain event when a results input actually changes, and one handler per event calls `ParticipationResultCascade.RunAsync` after save (ADR 0001 dispatch). A participation's own totals and disqualification are recomputed inside its attempt methods so they commit with the attempt. Participant removal calls the cascade directly after its transaction commits, because event dispatch runs inside the open transaction and a deleted entity raises no event. Cross-aggregate inputs reach `Participation` as a `ResultInputs` value resolved by the cascade. Rejected: explicit calls from command handlers (forgettable); pre-save dispatch (reverses ADR 0001); a change-type plan table with flags.

## Consequences
A new input that feeds results needs an event on its aggregate and a handler calling the cascade. Ranking is not atomic with the edit. Reversing the decision means changing the cascade, its handlers and every aggregate event.

## Revisions

- The handlers and the direct callers run the cascade through `CommittedResultCascade`, the only caller of `ParticipationResultCascade.RunAsync`. The edit is already committed, so the run does not use the caller's cancellation, and each try gets its own DI scope. It is tried twice at most, without a wait because the caller is waiting for the answer. A failure is logged, a warning after the first try and an error after the second, and not answered: an error would say that a stored edit was not saved. After two failures the results stay out of date until the next edit that recalculates them.
