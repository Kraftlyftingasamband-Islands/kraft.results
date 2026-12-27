---
reaches: module-contract
---

# Live updates reach the Web host as server-sent events

## Context

Waiting-request numbers were read only on navigation. Alternatives: polling from the Web host every minute, or a SignalR hub on the API.

## Decision

The API streams server-sent events to the Web host, which already holds a live connection to the browser. A save or transaction commit that touches an entity affecting the numbers signals every open stream, which recomputes from the database and sends only on change. A periodic recount covers changes nothing saves, such as a lapsing request.

## Consequences

- Writes that bypass `SaveChanges` (`ExecuteUpdate`, `ExecuteDelete`) do not signal; the periodic recount covers them.
- The signal is in-process, so it assumes one API instance.

## Revisions

- The meet page reuses the transport for anonymous viewers: the API stream says only that a meet changed, and the web host shares one stream per meet. Viewers read results through the existing endpoints, so visibility has one rule.
- The stream of a platform in a running meet carries the platform's state itself, unlike the meet stream. Its readers are authorized for that platform, so there is no per-viewer visibility rule to keep in one place, and a second request per change would delay the screens.
