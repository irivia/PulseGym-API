# PulseGym Booking API

A gym class booking service with waitlists, built with **C# / .NET 8 (ASP.NET minimal APIs)**, **EF Core** and **SQLite**. It implements the contract in `API-SPEC.md`

## Design

-   **Layers.** `src/endpoints/EndPointManager.cs` holds routing, locking and HTTP responses. `src/booking/BookingHelper.cs` holds the business rules (booking, cancelling, promotion). `src/data/QueryHelper.cs` holds reusable queries. `src/models/` holds the entities and `src/dtos/` the request and response shapes that match the spec.
-   **Results, not exceptions.** `BookClass` and `CancelBooking` return an enum (`AlreadyBooked`, `MembershipExpired`, ...) and the endpoint maps it to a status code and the spec's error shape (`{ "error": { "code", "message" } }`).
-   **Waitlist.** Each waitlisted booking stores a 1-based position. When a _booked_ spot is cancelled, the helper loads the waitlist once, in order, marks expired members `skipped`, promotes the first member with an active membership and stops there. If nobody is eligible, `booked_count` goes down by one. Positions are then renumbered from 1 using that same in-memory list, so skipped, promoted and cancelled entries never leave gaps.
-   **Membership checks** compare `membership_expires_at` with the current UTC time at the moment of booking and of promotion, so a PATCH takes effect immediately.

## How race conditions are prevented

1.  **One critical section for all booking state.** `BookClass` and `CancelBooking` both run inside a single `SemaphoreSlim` (`bookings_lock`). The capacity check, the `booked_count` increment, the waitlist position and the promotion are therefore never interleaved, so the class can't be overbooked and positions can't be duplicated. Because both operations share the lock, a cancel can't promote someone while a booking is checking capacity.
2.  **Idempotency inside the same lock.** The `Idempotency-Key` lookup and the store of the response both happen in the critical section, in a `ConcurrentDictionary`. Two simultaneous requests with the same key run one after the other: the first creates the booking, the second finds the cached body and returns it with `200`.
3.  **Waitlist order = lock order.** Positions are assigned inside the lock, so "first come, first served" follows the order in which requests entered the critical section.
4.  **Always released.** Every lock is taken with `WaitAsync()` before a `try` and released in `finally`, so early returns (409, 404, 403) and exceptions can't leave the server stuck.
5.  **All or nothing.** Each operation changes entities in memory and commits them with one `SaveChangesAsync()`, which EF Core wraps in a single database transaction.
6.  **Safety net for creation.** `POST /members` and `POST /classes` take their own locks.
7.  **Reset** clears the idempotency cache along with the tables.

## What I would improve with more time

-   **Finer-grained locking:** One lock per class, so different classes book in parallel, with the idempotency key checked inside the class lock.
-   **Optimization:** More thought out queries, caching and better concurrency use.
-   **Testing:** Test the API spec more thoroughly and add better edge-case handling. 

## Authorship

The application code in this repository is completely hand written. AI assistance was used in a minor way, for this README and for some testing.
