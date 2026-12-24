---
reaches: hidden-invariant
---
# 0007. Read club admin rights from the database, not the token

## Context
The login token carries the user's roles and lives for 60 minutes. A club admin must lose access the moment they are removed, because the removal is what lets their athlete switch clubs. A club claim in the token, or a further role beside Admin, was rejected: both stay valid until the token expires.

## Decision
Club admin rights are a `ClubAdmin` record, looked up on every request that needs them (`ClubAdminAccess`). The token never carries a club. Endpoints for club admins check the record against the club of the resource, not only that the user is a club admin somewhere.
