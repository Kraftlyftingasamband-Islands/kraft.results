---
reaches: hidden-invariant
---
# 0009. Requested weights are stored apart from attempts

## Context
A live meet needs the weight a lifter asks for before the lift is judged. `Attempt` holds judged lifts, and its `Good` is not nullable. Making an attempt pending was considered: every reader of attempts (totals, places, records, disqualification, public results) would then have to leave pending rows out.

## Decision
A requested weight is its own entity. An `Attempt` row exists only once the lift is judged, so every reader of attempts may treat each row as a result.
