# Trade and clutch metrics

The service analyzes completed rounds from sessions that GRID marks valid. It retains source event IDs and round identity on the results.

- A trade occurs when a different teammate kills the original attacker within the configured window. The default window is 5,000 ms and includes both boundaries. Only enemy kills at or after the end of freeze time with known, distinct teams are eligible.
- A retaliation is paired with the latest unmatched eligible death of a teammate caused by that opponent. Each eligible death and each retaliation are used at most once in their respective roles. Trade latency is the difference between the two recorded timestamps. A negative timestamp difference leaves the pair unmatched.
- A clutch opportunity is the first moment in a round when a player is the sole living member of their team and at least one opponent is alive. The service uses the known roster and alive states at the end of freeze time, then applies observed changes during live play. It reports the opponent count at that first moment.
- Clutch success follows the team result. Success is unknown when GRID does not identify a winner from the two teams. Rounds without a usable baseline have `HasClutchBaseline` set to false and produce no opportunities.
