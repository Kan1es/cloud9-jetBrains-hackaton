# Operator statistics

The service analyzes completed rounds from sessions that GRID marks valid. A player enters the round denominator if GRID shows the player in a round-start or buy-end roster, an enemy kill in the round identifies them, or the weapon tracker observes them holding an Operator.

| Metric | Denominator or coverage |
| --- | --- |
| Rounds with Operator | Unique player-rounds with an observed possession interval. The observed-round count is the comparison denominator. The number of rounds with an inventory snapshot is reported separately so absence of evidence can be seen. |
| Opening kills and deaths | Rounds with a freeze-time end marker and an identifiable first enemy kill at or after it, ordered by sequence and event index. Teamkills and suicides do not count. |
| Opening kills and deaths while holding | An opening kill or death overlaps an observed interval. A death at the loss boundary counts when the death event closes the interval. If the player was involved in the opening and has no observed possession interval, the result is unknown. |
| Confirmed Operator kills and deaths | Enemy kills with an unambiguous `operator` increment in GRID's weapon kill counters. Known-weapon counts and totals for enemy kills and deaths are exposed separately. Possession alone provides no weapon attribution. |
| Buy-end economy | Credits, loadout value and net worth from the player's snapshot at the end of freeze time. Each mean uses its own non-null sample count. A reported zero is included. An empty metric has a null mean. |

These are coverage-limited counts. Sparse inventory or event data can leave actual Operator use unobserved, even in a valid session.
