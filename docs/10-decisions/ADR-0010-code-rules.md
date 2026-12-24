# ADR-0010: Schedules, passwords and visitor rules

- **Status:** Accepted
- **Date:** 2026-12-24

## Decision

- A dynamic code can have one schedule, one password and up to 20 visitor rules with up to 5 conditions each.
- A scan is decided in this order: code status, schedule, password, first matching visitor rule, normal destination. The link is then
  checked against the blocked websites, as before.
- `CodeRuleEvaluator` makes the decisions without a database or a clock. The redirect and the test box in the app use the same code.
- **Plans:** adding or changing needs `code_rules`. Evaluating never does. After a plan ends, rules keep working and can still be
  removed or switched off.

### Speed and failure

- `qr_codes` has three flags, `has_schedule`, `has_password` and `has_visitor_rules`, saved in the same transaction as the rows. The
  redirect reads them with the code, so a code without rules needs no extra query.
- The flags also decide what happens when something fails. If visitor rules can't be read, the normal destination opens. If a schedule
  or password can't be read or its row is missing, the code stays closed with a "try again" page.
- An unreadable or incomplete rule is skipped, never treated as a rule with fewer conditions.

### Schedule

- One window per code, stored in UTC and entered in the organization's time zone. The start is included and the end is not.
- `qr_schedules.fallback_url` is new. Outside the window it opens instead of the notice, without asking for the password. These scans are
  not counted.
- Switching a schedule or password off deletes its row. No unused password hash stays behind.

### Password

- The page is plain HTML without script. It posts to the same address, and the right password answers with 303, so the browser does not
  send the password on. One scan is counted, at that moment.
- **The password page has no `form-action`.** Chrome and Safari apply it to redirects after a form, and Firefox does not. We tried it in
  Chrome 159: with `form-action 'self'` the visitor stays on the form. Naming the destination would reveal it before the password. An
  intermediate page with a refresh also works, but it adds a step, and a list such as `http: https:` can still stop a destination that
  opens an app. The page has no script and encodes every value, so little is lost. The other public pages keep `form-action 'self'`.
- Only wrong passwords count, in windows of ten minutes: 10 per address and code, 50 per address over all codes. An IPv6 /64 is one
  address. After 100 wrong ones for a code, each address gets one try. After 300 the code waits for the window to end.
- So one address gets about 1,400 guesses a day and can't close a code for others. Closing one takes about 210 addresses, and lasts at
  most ten minutes unless the attack goes on.
- The counters are in memory. With several API instances the limits apply to each instance, and a restart clears them.
- The password is never logged, audited, returned or accepted in a URL.

### Visitor rules

- Conditions: device, operating system, country, language, weekday and time of day. All must match. Weekday and time use the
  organization's time zone.
- Country needs `Redirect:CountryHeader`. Without it country conditions never match, and the app says so.
- Language is the first choice in `Accept-Language`, without its region.
- Known bots have no device, so link previews usually get the normal destination.

### Safety

- Every link is checked when saved and again on each scan. A blocked rule link shows the "blocked" page.
- A reviewer of an abuse report sees all links of the code and whether it asks for a password, because a harmful link can hide there.

## Consequences

- A code with visitor rules costs three more small queries, one with a schedule or password one more each.
- Many iPads report themselves as a Mac, so a tablet rule misses them.
- A shared password protects against casual visitors. It is not a sign-in, and the destination itself stays public.
- `backend/database/validation/0006_code_rules_checks.sql` finds flags that differ from the rows.
