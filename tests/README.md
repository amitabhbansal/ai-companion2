# Chat history regression tests

Run all cases, including the SQL Server timestamp-tie regression:

```sh
dotnet test tests/ai-companion2.Tests/ai-companion2.Tests.csproj
```

Set `COMPANION_TEST_SQLSERVER_CONNECTION_STRING` in the test process environment
to a SQL Server connection before running the full suite. Do not commit credentials.
The SQL Server case creates a uniquely named `CompanionHistoryTests_...` database
and deletes it in `finally`; the login needs permission to create and drop databases.
The configured application database is not modified.

All cases except the SQL Server GUID-order, delete/index race and worker reliability regressions use temporary SQLite databases
and fake model/memory dependencies. To run those without SQL Server:

```sh
dotnet test tests/ai-companion2.Tests/ai-companion2.Tests.csproj --filter 'Category!=SqlServer'
```

The SQL Server case gives m06 and m07 identical timestamps and GUIDs whose SQL Server
and .NET order differs. History cases assert the exact m06-through-m25 sequence;
recall cases prepend only the authorized older fixture. No automated test calls a
real LLM or Qdrant.

The current suite contains 48 cases: recent-history/order, normal/streaming recall
and outage fallback, interrupted-stream persistence, worker retry scheduling/
terminal failure, configuration overrides, and invalid-configuration startup rejection.
Non-default recall limits and worker retry limits/delay caps are exercised.
The worker backlog regression queues two jobs with a 60-second idle poll interval
and requires both to finish within ten seconds, with one indexing call per message.
An actual MeterListener verifies pending measurements decrease from 2 to 1 to 0;
another case checks that active reservations and scheduled retries count, while
completed/terminal jobs do not. Metric-listener tests run without other collections
in parallel to avoid mixing observations from different synthetic databases.
Deletion coverage includes atomic cleanup enqueue/cascade, unauthorized deletion,
transaction rollback, retry beyond the indexing attempt cap/restart, replaced-owner
completion rejection, and real SQL Server concurrent conversation/companion deletion
while indexing is paused. The race fixtures use isolated `CompanionDeletionTests_...`
databases and fake external writes; the SQL provider's actual transaction locks are exercised.
Ten worker reliability cases use isolated `CompanionWorkerTests_...` databases:
exhausted/legacy-over-limit expired claims, active final attempts, cancellation/restart
at the final attempt, recoverable expired claims, a synchronized two-worker candidate
race, and expired/replaced-owner completion/failure guards. The shutdown test cancels
the hosted worker; it does not kill the OS process. External indexing is faked.
See [memory validation and remaining work](../docs/memory-status.md)
for live-demo status and limitations.
