#!/usr/bin/env python3
"""
PulseGym Booking API stress test.

Targets the contract in API-SPEC.md and hammers the six "rules your app must follow":
  1. never overbook        2. FIFO waitlist         3. skip ineligible members
  4. idempotency           5. all-or-nothing        6. clean waitlist positions

"""
import argparse
import http.client
import json
import random
import sys
import threading
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
from urllib.parse import urlparse


def iso(dt):
    return dt.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def now():
    return datetime.now(timezone.utc)


class Resp:
    """status == 0 means a transport-level failure (connection error, timeout)."""
    __slots__ = ("status", "text", "_json", "_parsed")

    def __init__(self, status, text):
        self.status, self.text, self._json, self._parsed = status, text, None, False

    @property
    def json(self):
        if not self._parsed:
            self._parsed = True
            try:
                self._json = json.loads(self.text)
            except ValueError:
                self._json = None
        return self._json


def view_errors(v, cap):
    """Structural invariants every GET /classes/{id} snapshot must satisfy."""
    if not isinstance(v, dict):
        return ["class view is not a JSON object"]
    try:
        booked, wl, bc = v["booked_member_ids"], v["waitlist"], v["booked_count"]
    except KeyError as k:
        return [f"class view missing field {k}"]
    errs = []
    if bc > cap:
        errs.append(f"OVERBOOKED: booked_count={bc} > capacity={cap}")
    if bc != len(booked):
        errs.append(f"booked_count={bc} != len(booked_member_ids)={len(booked)}")
    if len(set(booked)) != len(booked):
        errs.append("duplicate member in booked_member_ids")
    positions = [w.get("position") for w in wl]
    if positions != list(range(1, len(wl) + 1)):
        errs.append(f"waitlist positions not 1..n: {positions[:12]}")
    wm = [w.get("member_id") for w in wl]
    if len(set(wm)) != len(wm):
        errs.append("duplicate member on waitlist")
    if set(wm) & set(booked):
        errs.append("member both booked and waitlisted")
    wb = [w.get("booking_id") for w in wl]
    if len(set(wb)) != len(wb):
        errs.append("duplicate booking_id on waitlist")
    if wl and bc != cap:
        errs.append(f"waitlist has {len(wl)} entries but booked_count={bc} < capacity={cap}")
    if v.get("capacity") != cap:
        errs.append(f"capacity field is {v.get('capacity')}, expected {cap}")
    return errs


class Stress:
    def __init__(self, a):
        self.a = a
        u = urlparse(a.base_url)
        self.host, self.port = u.hostname, u.port or 80
        self.tls = threading.local()
        self.pool = ThreadPoolExecutor(max_workers=a.concurrency)
        self.lat, self.lat_lock = [], threading.Lock()
        self.failures, self.fail_count, self.fail_lock = [], 0, threading.Lock()
        self.rid = uuid.uuid4().hex[:6]
        self.future = iso(now() + timedelta(days=365))
        self.starts = iso(now() + timedelta(days=7))
        self.past = iso(now() - timedelta(days=1))

    # ------------------------------------------------------------------ plumbing
    def check(self, cond, msg):
        if not cond:
            with self.fail_lock:
                self.fail_count += 1
                if len(self.failures) < 30:
                    self.failures.append(msg)
        return bool(cond)

    def req(self, method, path, body=None, headers=None):
        hdrs = {"Accept": "application/json"}
        data = None
        if body is not None:
            data = json.dumps(body).encode()
            hdrs["Content-Type"] = "application/json"
        if headers:
            hdrs.update(headers)
        for attempt in (0, 1):
            conn = getattr(self.tls, "conn", None)
            reused = conn is not None
            if conn is None:
                conn = http.client.HTTPConnection(self.host, self.port, timeout=self.a.timeout)
                self.tls.conn = conn
            t0 = time.perf_counter()
            try:
                conn.request(method, path, body=data, headers=hdrs)
                r = conn.getresponse()
                text = r.read().decode("utf-8", "replace")
                with self.lat_lock:
                    self.lat.append(time.perf_counter() - t0)
                return Resp(r.status, text)
            except (OSError, http.client.HTTPException) as e:
                conn.close()
                self.tls.conn = None
                if attempt == 0 and reused and method == "GET":
                    continue  # stale keep-alive socket; safe to retry reads
                self.check(False, f"transport error on {method} {path}: {e!r}")
                return Resp(0, "")

    def burst(self, fns):
        """Run callables in parallel; when possible release them all at the same instant."""
        n = len(fns)
        barrier = threading.Barrier(n) if 1 < n <= self.a.concurrency else None

        def wrap(f):
            if barrier:
                try:
                    barrier.wait(timeout=30)
                except threading.BrokenBarrierError:
                    pass
            return f()

        futs = [self.pool.submit(wrap, f) for f in fns]
        return [f.result() for f in futs]

    # ------------------------------------------------------------------ API helpers
    def ident(self, kind, *parts):
        return "-".join([kind, self.rid, *map(str, parts)])

    def mk_members(self, ids, expires=None):
        rs = self.burst([
            (lambda i=i: self.req("POST", "/members", {
                "id": i, "name": f"Member {i}",
                "membership_expires_at": expires or self.future}))
            for i in ids])
        for i, r in zip(ids, rs):
            self.check(r.status == 201, f"create member {i}: got {r.status} {r.text[:100]}")

    def mk_class(self, cid, cap):
        r = self.req("POST", "/classes", {"id": cid, "name": f"Class {cid}", "capacity": cap,
                                          "starts_at": self.starts})
        self.check(r.status == 201, f"create class {cid}: got {r.status} {r.text[:100]}")

    def book(self, cid, mid, key=None):
        return self.req("POST", f"/classes/{cid}/bookings", {"member_id": mid},
                        {"Idempotency-Key": key or uuid.uuid4().hex})

    def cancel(self, bid):
        return self.req("DELETE", f"/bookings/{bid}")

    def get_class(self, cid):
        return self.req("GET", f"/classes/{cid}")

    def get_booking(self, bid):
        return self.req("GET", f"/bookings/{bid}")

    def expire(self, mid):
        r = self.req("PATCH", f"/members/{mid}", {"membership_expires_at": self.past})
        self.check(r.status == 200, f"expire {mid}: got {r.status}")

    def check_error(self, r, status, code, label):
        self.check(r.status == status, f"{label}: expected {status}, got {r.status} {r.text[:100]}")
        j = r.json
        e = j.get("error") if isinstance(j, dict) else None
        self.check(isinstance(e, dict) and e.get("code") == code and isinstance(e.get("message"), str),
                   f"{label}: expected error code '{code}' in standard shape, got {r.text[:100]}")

    def class_view(self, cid, cap, label):
        r = self.get_class(cid)
        if not self.check(r.status == 200 and isinstance(r.json, dict),
                          f"{label}: GET class -> {r.status}"):
            return None
        for e in view_errors(r.json, cap):
            self.check(False, f"{label}: {e}")
        return r.json

    # ------------------------------------------------------------------ scenarios
    def s_validation(self):
        """Contract and error-shape checks, some fired in parallel."""
        cid, mid, mid2 = self.ident("c", "val"), self.ident("m", "val1"), self.ident("m", "val2")
        self.mk_class(cid, 2)
        self.mk_members([mid, mid2])
        url = f"/classes/{cid}/bookings"

        for r in self.burst([lambda: self.req("POST", url, {"member_id": mid}) for _ in range(20)]):
            self.check_error(r, 400, "invalid_request", "missing Idempotency-Key")
        self.check_error(self.book(self.ident("c", "nope"), mid), 404, "class_not_found", "unknown class")
        self.check_error(self.book(cid, self.ident("m", "nope")), 404, "member_not_found", "unknown member")
        self.check_error(self.req("GET", "/classes/nope-" + self.rid), 404, "class_not_found", "GET unknown class")
        self.check_error(self.req("POST", "/members", {"id": mid, "name": "x",
                                                       "membership_expires_at": self.future}),
                         409, "member_exists", "duplicate member")
        self.check_error(self.req("POST", "/classes", {"id": cid, "name": "x", "capacity": 1,
                                                       "starts_at": self.starts}),
                         409, "class_exists", "duplicate class")
        self.check_error(self.req("POST", "/classes", {"id": self.ident("c", "zero"), "name": "x",
                                                       "capacity": 0, "starts_at": self.starts}),
                         400, "invalid_request", "capacity 0")
        self.check_error(self.req("POST", "/members", {"id": self.ident("m", "inc")}),
                         400, "invalid_request", "incomplete member")

        r = self.book(cid, mid)
        j = r.json or {}
        self.check(r.status == 201 and j.get("status") == "booked" and j.get("class_id") == cid
                   and j.get("member_id") == mid and j.get("booking_id"), f"booked shape: {r.status} {r.text[:120]}")
        self.check_error(self.book(cid, mid), 409, "already_booked", "second booking same class")

        self.expire(mid2)
        self.check_error(self.book(cid, mid2), 403, "membership_inactive", "expired member")

        bid = j.get("booking_id")
        gb = self.get_booking(bid)
        gj = gb.json or {}
        self.check(gb.status == 200 and gj.get("status") == "booked" and gj.get("waitlist_position") is None,
                   f"GET booking shape: {gb.text[:120]}")
        c1 = self.cancel(bid)
        self.check(c1.status == 200 and (c1.json or {}).get("status") == "cancelled"
                   and (c1.json or {}).get("promoted_booking_id") is None, f"cancel shape: {c1.text[:120]}")
        self.check_error(self.cancel(bid), 409, "already_cancelled", "cancel twice")
        self.class_view(cid, 2, "validation final")

    def s_overbooking(self):
        """Many members, one small class, all at the same instant."""
        n, cap = self.a.members, self.a.capacity
        cid = self.ident("c", "over")
        mids = [self.ident("m", "over", i) for i in range(n)]
        self.mk_class(cid, cap)
        self.mk_members(mids)
        rs = self.burst([(lambda m=m: self.book(cid, m)) for m in mids])
        got = {}
        for m, r in zip(mids, rs):
            if self.check(r.status == 201 and isinstance(r.json, dict), f"book {m}: {r.status} {r.text[:100]}"):
                got[m] = r.json
        booked = {m for m, j in got.items() if j.get("status") == "booked"}
        waited = {m: j for m, j in got.items() if j.get("status") == "waitlisted"}
        self.check(len(booked) == min(cap, n), f"{len(booked)} members told 'booked', expected {min(cap, n)}")
        self.check(len(waited) == max(0, n - cap), f"{len(waited)} waitlisted, expected {max(0, n - cap)}")
        self.check(sorted(j.get("waitlist_position") for j in waited.values()) == list(range(1, len(waited) + 1)),
                   "waitlist_position values from responses are not exactly 1..k")
        self.check(len({j["booking_id"] for j in got.values()}) == len(got), "duplicate booking_id issued")
        v = self.class_view(cid, cap, "overbooking")
        if v:
            self.check(set(v["booked_member_ids"]) == booked, "class view booked set != members told 'booked'")
            self.check([w["member_id"] for w in v["waitlist"]]
                       == sorted(waited, key=lambda m: waited[m]["waitlist_position"]),
                       "class view waitlist order != positions handed out in responses")
            self.check({w["booking_id"] for w in v["waitlist"]} == {j["booking_id"] for j in waited.values()},
                       "waitlist booking ids differ from those returned at booking time")
        for m, j in list(got.items())[:50]:
            g = self.get_booking(j["booking_id"])
            self.check(g.status == 200 and (g.json or {}).get("status") == j.get("status")
                       and (g.json or {}).get("waitlist_position") == j.get("waitlist_position"),
                       f"GET booking {j['booking_id']} disagrees with its creation response")

    def s_idempotency(self):
        """Same Idempotency-Key fired many times in parallel, for many members at once."""
        members, dups, cap = 30, 8, 10
        cid = self.ident("c", "idem")
        mids = [self.ident("m", "idem", i) for i in range(members)]
        keys = {m: "key-" + uuid.uuid4().hex for m in mids}
        self.mk_class(cid, cap)
        self.mk_members(mids)
        order = [m for m in mids for _ in range(dups)]
        random.shuffle(order)
        rs = self.burst([(lambda m=m: (m, self.book(cid, m, keys[m]))) for m in order])
        by = {}
        for m, r in rs:
            by.setdefault(m, []).append(r)
        for m, lst in by.items():
            codes = [r.status for r in lst]
            self.check(all(c in (200, 201) for c in codes), f"{m}: unexpected statuses {sorted(set(codes))}")
            self.check(codes.count(201) == 1, f"{m}: {codes.count(201)} responses were 201 (want exactly 1)")
            bodies = [r.json for r in lst if r.status in (200, 201)]
            self.check(all(b == bodies[0] for b in bodies), f"{m}: replayed bodies differ from each other")
            self.check(len({b.get("booking_id") for b in bodies if b}) == 1, f"{m}: more than one booking_id")
        v = self.class_view(cid, cap, "idempotency")
        if v:
            self.check(len(v["booked_member_ids"]) == cap and len(v["waitlist"]) == members - cap,
                       f"expected {cap} booked / {members - cap} waitlisted, got "
                       f"{len(v['booked_member_ids'])} / {len(v['waitlist'])}")
        m = mids[0]
        first = by[m][0].json
        again = self.book(cid, m, keys[m])
        self.check(again.status == 200 and again.json == first, f"sequential replay for {m}: {again.status}")

    def s_same_member_race(self):
        """One member, many different keys at once -> exactly one booking, the rest already_booked."""
        cid, mid = self.ident("c", "same"), self.ident("m", "same")
        self.mk_class(cid, 5)
        self.mk_members([mid])
        rs = self.burst([lambda: self.book(cid, mid) for _ in range(40)])
        ok = [r for r in rs if r.status == 201]
        self.check(len(ok) == 1, f"{len(ok)} bookings accepted for one member (want 1)")
        for r in rs:
            if r.status != 201:
                self.check_error(r, 409, "already_booked", "duplicate-member race")
        v = self.class_view(cid, 5, "same-member")
        if v:
            self.check(v["booked_member_ids"].count(mid) + sum(w["member_id"] == mid for w in v["waitlist"]) == 1,
                       "member appears more than once in class view")

    def _fill(self, cid, cap, waiters, tag):
        """Book `cap` members, then `waiters` more strictly in order. Returns (booked, waitlisted) lists of (mid, bid)."""
        mids = [self.ident("m", tag, i) for i in range(cap + waiters)]
        self.mk_class(cid, cap)
        self.mk_members(mids)
        booked, waitlisted = [], []
        for i, m in enumerate(mids):
            r = self.book(cid, m)
            j = r.json or {}
            want = "booked" if i < cap else "waitlisted"
            self.check(r.status == 201 and j.get("status") == want, f"{tag} setup {m}: {r.status} {r.text[:100]}")
            (booked if i < cap else waitlisted).append((m, j.get("booking_id")))
        return booked, waitlisted

    def s_cancel_storm(self):
        """Cancel every booked spot at once (plus mid-list waitlist cancels) while pollers watch."""
        cap, waiters = 5, 40
        cid = self.ident("c", "storm")
        booked, wl = self._fill(cid, cap, waiters, "storm")
        stop = threading.Event()

        def poll():
            while not stop.is_set():
                self.class_view(cid, cap, "storm poll")
                time.sleep(0.005)

        pollers = [threading.Thread(target=poll) for _ in range(4)]
        for p in pollers:
            p.start()
        middle = wl[5:15]
        fns = [(lambda b=b: ("booked", self.cancel(b[1]))) for b in booked]
        fns += [(lambda b=b: ("wait", self.cancel(b[1]))) for b in middle]
        rs = self.burst(fns)
        stop.set()
        for p in pollers:
            p.join()
        promoted = []
        for kind, r in rs:
            j = r.json or {}
            self.check(r.status == 200 and j.get("status") == "cancelled", f"cancel ({kind}): {r.status} {r.text[:100]}")
            if kind == "booked":
                promoted.append(j.get("promoted_booking_id"))
            else:
                self.check(j.get("promoted_booking_id") is None, "cancelling a waitlist entry reported a promotion")
        self.check(None not in promoted and len(set(promoted)) == len(promoted),
                   f"promotions null or duplicated: {promoted}")
        self.check(set(promoted) == {b for _, b in wl[:cap]}, "promoted entries are not the first 5 waitlisted (FIFO broken)")
        v = self.class_view(cid, cap, "storm final")
        if v:
            self.check(set(v["booked_member_ids"]) == {m for m, _ in wl[:cap]}, "wrong members hold the spots after storm")
            self.check([w["member_id"] for w in v["waitlist"]] == [m for m, _ in wl[15:]],
                       "remaining waitlist order changed or has wrong members")

    def s_double_cancel(self):
        """Same booking cancelled 30x at once -> one 200, one promotion, rest already_cancelled."""
        cid = self.ident("c", "dbl")
        booked, wl = self._fill(cid, 2, 5, "dbl")
        victim = booked[0][1]
        rs = self.burst([lambda: self.cancel(victim) for _ in range(30)])
        ok = [r for r in rs if r.status == 200]
        self.check(len(ok) == 1, f"{len(ok)} cancels returned 200 (want exactly 1)")
        for r in rs:
            if r.status != 200:
                self.check_error(r, 409, "already_cancelled", "double cancel")
        if ok:
            self.check((ok[0].json or {}).get("promoted_booking_id") == wl[0][1], "wrong/missing promotion on cancel")
        v = self.class_view(cid, 2, "double-cancel")
        if v:
            self.check(set(v["booked_member_ids"]) == {booked[1][0], wl[0][0]}, "wrong booked set (double promotion?)")
            self.check([w["member_id"] for w in v["waitlist"]] == [m for m, _ in wl[1:]], "waitlist wrong after double cancel")

    def s_skip_ineligible(self):
        """Expired members at the head of the waitlist are skipped; 20 classes in parallel."""
        def one(i):
            cid = self.ident("c", "skip", i)
            booked, wl = self._fill(cid, 1, 4, f"skip{i}")
            b, c, d, e = wl
            self.expire(b[0])
            self.expire(c[0])
            r = self.cancel(booked[0][1])
            self.check((r.json or {}).get("promoted_booking_id") == d[1],
                       f"[{cid}] expected promotion of 3rd waitlister, got {r.text[:100]}")
            for who in (b, c):
                g = self.get_booking(who[1])
                self.check((g.json or {}).get("status") == "skipped" and (g.json or {}).get("waitlist_position") is None,
                           f"[{cid}] expected 'skipped', got {g.text[:100]}")
            v = self.class_view(cid, 1, f"skip {cid}")
            if v:
                self.check(v["booked_member_ids"] == [d[0]] and [w["member_id"] for w in v["waitlist"]] == [e[0]],
                           f"[{cid}] wrong state after skip: {json.dumps(v)[:200]}")
            self.expire(e[0])
            r = self.cancel(d[1])
            self.check(r.status == 200 and (r.json or {}).get("promoted_booking_id") is None,
                       f"[{cid}] all-ineligible waitlist should give promoted_booking_id=null, got {r.text[:100]}")
            self.check((self.get_booking(e[1]).json or {}).get("status") == "skipped", f"[{cid}] last waiter not skipped")
            v = self.class_view(cid, 1, f"skip2 {cid}")
            if v:
                self.check(v["booked_count"] == 0 and v["waitlist"] == [], f"[{cid}] class should be empty: {json.dumps(v)[:200]}")

        self.burst([(lambda i=i: one(i)) for i in range(20)])

    def s_chaos(self):
        """Random bookings, retries, cancels and expiries while pollers check invariants continuously."""
        cap, n = 15, self.a.members * 2
        cid = self.ident("c", "chaos")
        mids = [self.ident("m", "chaos", i) for i in range(n)]
        self.mk_class(cid, cap)
        self.mk_members(mids)
        expired, bookings, cancelled, promoted = set(), {}, set(), []
        lock, stop = threading.Lock(), threading.Event()

        def poll():
            while not stop.is_set():
                self.class_view(cid, cap, "chaos poll")
                time.sleep(0.005)

        def expirer(m):
            time.sleep(random.random() * 0.4)
            with lock:
                expired.add(m)  # recorded before sending, so a 403 is explainable
            self.expire(m)

        def actor(m):
            time.sleep(random.random() * 0.4)
            key = uuid.uuid4().hex
            r = self.book(cid, m, key)
            if r.status == 201:
                with lock:
                    bookings[m] = r.json["booking_id"]
                if random.random() < 0.25:
                    r2 = self.book(cid, m, key)
                    self.check(r2.status == 200 and r2.json == r.json, f"chaos replay for {m}: {r2.status}")
            else:
                with lock:
                    was_expired = m in expired
                self.check(r.status == 403 and was_expired, f"chaos book {m}: {r.status} {r.text[:100]}")
            if m in bookings and random.random() < 0.4:
                time.sleep(random.random() * 0.2)
                c = self.cancel(bookings[m])
                self.check(c.status in (200, 409), f"chaos cancel {m}: {c.status} {c.text[:100]}")
                if c.status == 200:
                    with lock:
                        cancelled.add(m)
                        if (c.json or {}).get("promoted_booking_id"):
                            promoted.append(c.json["promoted_booking_id"])

        pollers = [threading.Thread(target=poll) for _ in range(4)]
        for p in pollers:
            p.start()
        with ThreadPoolExecutor(max_workers=min(len(mids), self.a.concurrency)) as ex:
            futs = [ex.submit(actor, m) for m in mids]
            futs += [ex.submit(expirer, m) for m in random.sample(mids, n // 10)]
            for f in futs:
                f.result()
        stop.set()
        for p in pollers:
            p.join()

        self.check(len(set(promoted)) == len(promoted), "same booking promoted more than once")
        v = self.class_view(cid, cap, "chaos final")
        if not v:
            return
        in_wl = {w["member_id"]: w for w in v["waitlist"]}
        in_booked = set(v["booked_member_ids"])
        statuses = {"booked": 0}
        for m, bid in bookings.items():
            g = self.get_booking(bid)
            j = g.json or {}
            st = j.get("status")
            self.check(g.status == 200 and st in ("booked", "waitlisted", "cancelled", "skipped"),
                       f"chaos GET booking {bid}: {g.status} {g.text[:100]}")
            statuses[st] = statuses.get(st, 0) + 1
            self.check((st == "waitlisted") == (j.get("waitlist_position") is not None),
                       f"{bid}: waitlist_position must be non-null only when waitlisted")
            if st == "booked":
                self.check(m in in_booked, f"{m} is 'booked' via GET booking but not in class view")
            elif st == "waitlisted":
                self.check(m in in_wl and in_wl[m]["position"] == j.get("waitlist_position")
                           and in_wl[m]["booking_id"] == bid, f"{m} waitlisted but class view disagrees")
            else:
                self.check(m not in in_booked and m not in in_wl, f"{m} is '{st}' but still listed in class view")
            if m in cancelled:
                self.check(st == "cancelled", f"{m} cancel returned 200 but status is '{st}'")
        self.check(statuses.get("booked", 0) == v["booked_count"],
                   f"{statuses.get('booked', 0)} bookings say 'booked' but booked_count={v['booked_count']}")

    def s_throughput(self):
        """Wide load: many members across several classes. Every request should succeed and totals must add up."""
        total, classes, cap = self.a.load, 10, 20
        cids = [self.ident("c", "load", i) for i in range(classes)]
        mids = [self.ident("m", "load", i) for i in range(total)]
        for c in cids:
            self.mk_class(c, cap)
        self.mk_members(mids)
        plan = [(m, random.choice(cids)) for m in mids]
        t0 = time.perf_counter()
        rs = self.burst([(lambda m=m, c=c: self.book(c, m)) for m, c in plan])
        dt = time.perf_counter() - t0
        per = {c: 0 for c in cids}
        for (m, c), r in zip(plan, rs):
            self.check(r.status == 201, f"load book {m}->{c}: {r.status} {r.text[:80]}")
            per[c] += 1
        for c in cids:
            v = self.class_view(c, cap, f"load {c}")
            if v:
                self.check(v["booked_count"] == min(cap, per[c]) and len(v["waitlist"]) == max(0, per[c] - cap),
                           f"{c}: expected {min(cap, per[c])} booked / {max(0, per[c] - cap)} waitlisted, "
                           f"got {v['booked_count']} / {len(v['waitlist'])}")
        print(f"      {total} bookings in {dt:.2f}s = {total / dt:.0f} req/s")

    # ------------------------------------------------------------------ driver
    def wait_health(self):
        deadline = time.time() + self.a.health_wait
        while time.time() < deadline:
            r = self.req("GET", "/health")
            if r.status == 200 and (r.json or {}).get("status") == "ok":
                return True
            time.sleep(0.5)
        return False


def pct(sorted_vals, p):
    return sorted_vals[min(len(sorted_vals) - 1, int(p * (len(sorted_vals) - 1)))] if sorted_vals else 0.0


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--base-url", default="http://localhost:8080")
    ap.add_argument("--members", type=int, default=200, help="members racing for the overbooking class (default 200)")
    ap.add_argument("--capacity", type=int, default=10, help="capacity of the overbooking class (default 10)")
    ap.add_argument("--load", type=int, default=2000, help="bookings in the throughput scenario (default 2000)")
    ap.add_argument("--concurrency", type=int, default=256, help="max parallel requests (default 256)")
    ap.add_argument("--timeout", type=float, default=30.0, help="per-request timeout seconds")
    ap.add_argument("--health-wait", type=float, default=30.0, help="seconds to wait for /health")
    ap.add_argument("--only", default="", help="comma-separated scenario names to run")
    ap.add_argument("--seed", type=int, default=None)
    ap.add_argument("--no-reset", action="store_true", help="skip POST /admin/reset")
    a = ap.parse_args()
    if a.members > a.concurrency:
        print(f"note: --members ({a.members}) > --concurrency ({a.concurrency}); "
              "the burst will not be perfectly simultaneous", file=sys.stderr)
    seed = a.seed if a.seed is not None else random.randrange(1 << 30)
    random.seed(seed)

    s = Stress(a)
    print(f"PulseGym stress test -> {a.base_url}  (seed {seed})")
    if not s.wait_health():
        print(f"FAIL: {a.base_url}/health did not return 200 {{\"status\":\"ok\"}} within {a.health_wait}s")
        return 1
    if not a.no_reset:
        r = s.req("POST", "/admin/reset")
        if r.status != 204:
            print(f"FAIL: POST /admin/reset returned {r.status}, expected 204")
            return 1

    scenarios = [
        ("validation", s.s_validation), ("overbooking", s.s_overbooking),
        ("idempotency", s.s_idempotency), ("same_member_race", s.s_same_member_race),
        ("cancel_storm", s.s_cancel_storm), ("double_cancel", s.s_double_cancel),
        ("skip_ineligible", s.s_skip_ineligible), ("chaos", s.s_chaos),
        ("throughput", s.s_throughput),
    ]
    if a.only:
        wanted = {x.strip() for x in a.only.split(",")}
        unknown = wanted - {n for n, _ in scenarios}
        if unknown:
            print(f"unknown scenario(s): {', '.join(sorted(unknown))}")
            return 2
        scenarios = [x for x in scenarios if x[0] in wanted]

    failed = []
    t_all = time.perf_counter()
    for name, fn in scenarios:
        s.failures, s.fail_count = [], 0
        print(f"[ RUN  ] {name}  -  {(fn.__doc__ or '').strip().splitlines()[0]}")
        t0 = time.perf_counter()
        try:
            fn()
        except Exception as e:  # a crashing scenario is a failure, not a reason to stop
            s.check(False, f"scenario crashed: {e!r}")
        dt = time.perf_counter() - t0
        if s.fail_count:
            failed.append(name)
            print(f"[ FAIL ] {name}  ({s.fail_count} failed checks, {dt:.1f}s)")
            for m in s.failures:
                print(f"         - {m}")
            if s.fail_count > len(s.failures):
                print(f"         ... and {s.fail_count - len(s.failures)} more")
        else:
            print(f"[  OK  ] {name}  ({dt:.1f}s)")

    lat = sorted(s.lat)
    print("\n--- latency over all requests ---")
    print(f"requests {len(lat)}   p50 {pct(lat, .5) * 1000:.1f} ms   p95 {pct(lat, .95) * 1000:.1f} ms   "
          f"p99 {pct(lat, .99) * 1000:.1f} ms   max {(lat[-1] if lat else 0) * 1000:.1f} ms")
    print(f"wall time {time.perf_counter() - t_all:.1f}s   (re-run with --seed {seed} to repeat the random parts)")
    if failed:
        print(f"\nRESULT: FAILED  ({len(failed)}/{len(scenarios)} scenarios: {', '.join(failed)})")
        return 1
    print(f"\nRESULT: PASSED  ({len(scenarios)}/{len(scenarios)} scenarios)")
    return 0


if __name__ == "__main__":
    sys.exit(main())