---
reaches: hidden-invariant
---
# 0006. A participation stores a copy of the club from the club history

## Context
A result counts for the club the lifter belonged to on the meet date. The club history (dated entries on the athlete) decides that. Club pages, records, team standings, rankings and the dashboard all read the club of a participation. Rejected: resolving the club from the history in every query, which puts a dated lookup in each reader and changes stored results that have no club; letting an admin set the club on a single participation, which lets it contradict the history.

## Decision
`Participation.ClubId` is a stored copy. Only the club history sets it: when a lifter is added, when an entry is added, corrected or removed, and when a meet's start date changes, in the same transaction. No endpoint takes a club for a participation. A new path that changes a meet date or a club entry must set it again.
