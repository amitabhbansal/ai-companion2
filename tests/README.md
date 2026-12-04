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

The two normal/streaming history cases use temporary SQLite databases. To run only
those without SQL Server:

```sh
dotnet test tests/ai-companion2.Tests/ai-companion2.Tests.csproj --filter 'Category!=SqlServer'
```

The SQL Server case gives m06 and m07 identical timestamps and GUIDs whose SQL Server
and .NET order differs. All three cases use the same exact m06-through-m25 assertions
and a fake AI client; no real LLM is called.
