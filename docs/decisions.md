# Design decisions

A running log of technical decisions in this API and the reasoning behind them.

## Vertical-slice architecture
Each operation (e.g. `SearchMovies`) owns its endpoint and handler in one folder under `Features/`. Adding a feature means adding a folder rather than editing shared controllers and services.
**Trade-off:** some duplication between slices. Shared code lives at the lowest level that covers every user: `Features/Common` for app-wide types, `Features/Movies` for code shared by Movies slices.

## Minimal APIs instead of controllers
Controllers group endpoints by resource and inject dependencies for every action. Minimal API endpoints are functions, so each slice registers its own endpoint (`MapSearchMovies()`) and asks only for what it needs.

## No mediator library
MediatR-style pipelines were considered. Minimal API endpoint filters cover the same cross-cutting needs natively, and at this project's size a mediator adds indirection without much benefit. (MediatR also moved to a commercial license in 2025.)

## Typed HttpClient via IHttpClientFactory
Avoids socket exhaustion (new client per call) and stale DNS (one static client forever). Base address and Bearer token are configured once at registration, so `TmdbClient` methods only build relative paths.

## `ITmdbClient` abstraction
Handlers depend on `ITmdbClient`, not the concrete `TmdbClient`, so they can be unit tested with a stub instead of real HTTP. It is registered with `AddHttpClient<ITmdbClient, TmdbClient>()`, so the implementation still receives the configured `HttpClient`. A second plain `AddScoped<ITmdbClient, TmdbClient>()` would override that registration and give the client an unconfigured `HttpClient`.

## Configuration: options pattern, validated on start
TMDB settings bind to `TmdbOptions` with `[Required]` and `ValidateOnStart()`, so missing config stops the app at startup instead of failing on the first request. Non-secret values live in `appsettings.json`; the token comes from user secrets locally and environment variables (`Tmdb__ApiKey`) elsewhere.

## Own response DTOs, mapped at the boundary
TMDB's shape is never returned to clients. `MovieMapper` builds full image URLs, normalizes missing values to `null` (null, empty and whitespace-only image paths all count as missing, so clients never get a broken URL), and parses dates into `DateOnly` with `TryParseExact` and the invariant culture (machine data shouldn't depend on server culture). If TMDB changes, only the mapping changes.

## Shared `PagedResponse<T>`
Every paged endpoint returns the same paging fields, so one generic wrapper lives in `Features/Common`. A slice with genuinely different paging needs would define its own.

## Validation: built-in minimal API validation
.NET 10's `AddValidation()` with DataAnnotations on parameters replaces manual `if` checks and returns a standard 400 ProblemDetails.

## Errors: ProblemDetails everywhere, honest status codes
All errors use RFC 9457 ProblemDetails with a `traceId`. Upstream (TMDB) failures map to **502 Bad Gateway**, not 500, so it's clear whether this API or its dependency failed. Exception details are logged server-side, never returned to clients.
Exceptions are reserved for unexpected failures; expected outcomes (e.g. "not in watchlist") will be decided per slice (Result pattern vs exceptions).

## Malformed requests: 400 ProblemDetails in every environment
A request can be rejected at two stages. **Validation** (`AddValidation()` + DataAnnotations) handles values that bind but break a rule, e.g. `?query=` or `page=0`, and returns a 400 ValidationProblem. **Binding** fails earlier, when a value can't be produced at all: a missing non-nullable `query`, or `page=abc`. In Development, minimal APIs run with `ThrowOnBadRequest` on, so a binding failure throws `BadHttpRequestException`; with no handler for it, `UseExceptionHandler` reports it as a 500.
A dedicated `BadHttpRequestExceptionHandler` maps `BadHttpRequestException` to a ProblemDetails response using the exception's own status code (400), so clients get the same honest 400 in every environment.
**Alternative considered:** making the parameter `string? query` so `[Required]` catches a missing value during validation. It fixes only that one parameter; unparseable values such as `page=abc` would still fail at binding.
Found by the search endpoint integration tests.

## Testing approach
- Expected values in tests are literals, never recomputed with the same logic as production code. Exception: tests of code that only *delegates* (e.g. a handler that returns the mapper's output) build the expected value with the collaborator, so mapping rules are asserted once, in the mapper's own tests
- Shared valid test data via builders plus record `with` expressions to vary one property per case
- Private helpers are tested through public behaviour
- `[Theory]` + `[InlineData]` for the same rule over several inputs (e.g. every form of "missing" image path); `[MemberData]` with `TheoryData<T>` when the inputs aren't compile-time constants (e.g. exception instances)
- Hand-written test doubles in `Tests/TestDoubles/` instead of a mocking library: a stub returns canned data or throws, and records the arguments it received
- Forwarding tests use values a bug couldn't produce by accident: a real `CancellationTokenSource` token (not `CancellationToken.None`), a non-default page
- Handlers must let upstream exceptions propagate unchanged so `UpstreamExceptionHandler` can map them to 502; tests check this with `Assert.ThrowsAnyAsync` + `Assert.Same`
- Record equality is shallow: collection properties compare by reference, so paged responses assert their fields and compare result lists element-wise with `Assert.Equal`, or the whole object structurally with `Assert.Equivalent`
- Plain xUnit assertions only. FluentAssertions was considered for deep equality but v8+ needs a commercial license; free alternatives (Shouldly, AwesomeAssertions) exist if assertion noise becomes a real problem

## Continuous integration
GitHub Actions (`.github/workflows/ci.yml`) restores, builds and runs all tests on every push to `main` and every pull request targeting it, on a fresh Ubuntu runner. The runner has no TMDB token: integration tests set a dummy `Tmdb:ApiKey` and stub TMDB's HTTP handler, so no secret is needed in CI.
`global.json` opts `dotnet test` into Microsoft.Testing.Platform (MTP) mode. xUnit v3 runs on MTP v2, which the .NET 10 SDK's legacy VSTest mode of `dotnet test` rejects. In MTP mode the solution is passed as a named option: `dotnet test --solution MovieLibrary.slnx`.
Actions are pinned to their major version (`@v7`), so patch and minor fixes arrive automatically; majors are upgraded when the run logs show deprecation warnings.

## Container image: multi-stage Dockerfile
The `Dockerfile` builds in two stages. The first uses the .NET SDK image to restore and `dotnet publish` the API in Release; the second starts from the much smaller ASP.NET runtime image and copies in only the published output. The final image carries no SDK, source code or NuGet cache, so it is smaller and has less attack surface.
- **Restore before copying the source:** the API's `.csproj` is copied and restored first, then the rest of the code. Docker caches each step, so a code-only change reuses the restored packages instead of downloading them again.
- **Only the API project is built:** `.dockerignore` leaves out the test project (plus `bin/`, `obj/`, `.git/`, `.vs/`, local notes and `*.user` files), so the Dockerfile targets `MovieLibrary.Api.csproj` directly and never the solution, which still references the tests. Tests run in CI before the image is built.
- **No secrets in the image:** the TMDB token is supplied when the container starts (`-e Tmdb__ApiKey=...`), never at build time. The container listens on port 8080, the default for .NET container images, and runs in the Production environment, so Swagger UI is not exposed.
- **CI builds the image** as its last step, so a commit with failing tests is never packaged.

## Dependency updates: Dependabot, staying on .NET 10 LTS
Dependabot (`.github/dependabot.yml`) checks NuGet packages, GitHub Actions and the Docker base images weekly and opens a PR for each update. Those PRs are reviewed like any other: check the diff, the size of the bump, whether the package ships in the image or only in tests, the release notes, and whether CI actually exercises what changed.
- **Major updates of the .NET Docker images and of the packages versioned with .NET (`Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Npgsql.*`) are ignored.** The app deliberately targets .NET 10 (LTS, supported until November 2028); moving to a new framework version is a decision, not a bot PR. The image tag must match `TargetFramework`: `aspnet:11.0` carries only the .NET 11 runtime, so the container would fail on start, yet CI stays green because it builds the image without running it. `Microsoft.AspNetCore.*` 11.x packages target only `net11.0` (as do EF Core 11 and the Npgsql 11 provider), so those PRs could never be merged.
- **Everything else still flows:** patch and minor updates (including security fixes), and majors of third-party packages such as Swashbuckle, whose versions don't follow .NET's.
- **Undoing it:** when the framework is upgraded, remove these `ignore` rules in the same PR that changes `TargetFramework`, the Dockerfile tags and these packages.
- **Commit messages:** Dependabot uses the `chore` prefix, because PRs are squash-merged and the PR title becomes the commit in `main`'s history.

**Alternative considered:** the `@dependabot ignore this major version` comment command does the same without a config change, but that setting lives on GitHub rather than in the repo, so it's invisible in code review and git history. The config file is versioned and explains itself.

## Local environment: Docker Compose
`compose.yml` at the repo root runs the API and PostgreSQL together with one command (`docker compose up -d --build`). The `api` service builds from the existing `Dockerfile`; `db` uses the official `postgres` image. Compose puts both on one project network, so the API reaches the database by service name (`db:5432`), whatever host port is mapped.
- **PostgreSQL 18, not 19:** 19 was released in November 2026; 18 has a year of patches and is known to work with the EF Core provider. Moving to 19 later is a normal, reviewed upgrade.
- **Data survives restarts:** a named volume (`pgdata`) is mounted at `/var/lib/postgresql`. From PostgreSQL 18 the image keeps its data in a version-specific folder under that path, so the older `/var/lib/postgresql/data` mount would lose data when the container is recreated.
- **Host port 15432:** Windows (Hyper-V/WSL) can reserve port ranges that include 5432, which makes the bind fail with an access-permissions error even though nothing is listening. Mapping `15432:5432` avoids the reserved range; check with `netsh interface ipv4 show excludedportrange protocol=tcp` if a port is refused.
- **No secrets in the repo or the image:** the Postgres password and TMDB token come from a gitignored `.env` file that Compose reads automatically (`${POSTGRES_PASSWORD}`, `${TMDB_API_KEY}`). `.env` is also listed in `.dockerignore`, because `build: .` sends the repo root as the build context and `COPY . .` would otherwise copy it into the build stage.
- **`depends_on` only orders startup:** it waits for the `db` container to start, not for Postgres to accept connections. A health check (`condition: service_healthy`) is added once the API actually uses the database.

## Persistence: EF Core with PostgreSQL
EF Core with the Npgsql provider stores data that TMDB doesn't have, starting with search metrics for the trending-searches feature that replaces the frontend's Appwrite collection.
- **Provider and versions:** `Npgsql.EntityFrameworkCore.PostgreSQL` 10.x and `Microsoft.EntityFrameworkCore.Design` 10.x (design-time only, so `PrivateAssets` keeps it out of consumers). The 11.x versions target only `net11.0`, so their majors are ignored in Dependabot like the other framework-versioned packages.
- **EF Core version pinned in the API project:** `Microsoft.EntityFrameworkCore.Relational` is referenced directly, at the same version as `Microsoft.EntityFrameworkCore.Design`. Design is design-time only (`PrivateAssets=all`), so the EF Core version it pulls in applies to the API project but does not flow to the test project, which only sees the lower minimum the Npgsql provider asks for. When Design moved to 10.0.16 the API was compiled against EF Core 10.0.16 while the tests shipped 10.0.15, and every integration test failed with `FileNotFoundException`. A direct `Relational` reference (which depends on `Microsoft.EntityFrameworkCore` of the same version) flows to both projects, and a Dependabot group (`efcore`: `Microsoft.EntityFrameworkCore*`, `Npgsql*`) keeps these packages in one PR so they are always tested together.
- **Where the code lives:** the entity (`SearchMetric`), `MovieLibraryDbContext` and the migrations sit in `Infrastructure/Persistence`. The entity isn't owned by one slice: the search slice will write metrics and the trending slice will read them.
- **Entity shape:** mirrors the Appwrite document (`SearchTerm`, `Count`, `MovieId`, and the poster, stored as `PosterPath`; see Trending searches). It is a class with settable properties, because EF tracks one instance and it is changed in place. `required` makes `SearchTerm` a `NOT NULL` column without a fake default; `string?` makes `PosterPath` nullable.
- **Unique index on `SearchTerm`:** "look up the term, create it if missing" can race when two requests search the same term at once. The index makes the database refuse the duplicate instead of relying on application code.
- **Connection string per environment, never in `appsettings`:** `ConnectionStrings:MovieLibrary` comes from user secrets when running from Visual Studio (`localhost:15432`, through the host port mapping) and from an environment variable in Compose (`db:5432`, over the Compose network, password reused from `.env`).
- **Migrations:** created and applied with `dotnet ef`, installed as a local tool pinned in `dotnet-tools.json` so every machine and CI use the same version as the Design package. Schema changes go through migrations only, never by hand in a database tool, so the database always matches the model snapshot. `dotnet ef database update` creates the database if it doesn't exist, so a typo in the database name silently creates a new one: check the database name in its first log lines. How migrations are applied outside development (at startup or as a deployment step) is decided with the deployment work.

## Trending searches: recorded by a separate POST
The frontend records a search after it gets results; the API replaces Appwrite with its own endpoint for that, rather than having the search endpoint record searches itself.
- **Why a separate endpoint:** `GET` requests are meant to be safe (no side effects), and caches, prefetching and retries can repeat them. Recording inside `GET /api/movies/search` would turn every repeated or prefetched GET into an extra count. A separate `POST` keeps search pure, makes recording explicit, and can be tested on its own. It also matches how the frontend works today, so the migration off Appwrite is a straight swap.
- **Trade-off accepted:** the client decides what gets recorded, so it can skip the call or send junk. The endpoint therefore validates and normalizes its input and never trusts client data more than it must.
- **Store TMDB's poster path, not a URL:** the client sends the poster, so a stored URL could point anywhere and would be shown to every user in the trending list. `SearchMetric` keeps only TMDB's `PosterPath`, and the API builds the full image URL on the way out with its own fixed base, the same way `MovieMapper` does for search results. This also lets the image size change without rewriting stored rows. The column was renamed with a migration (`RenameColumn`, checked to make sure EF didn't generate a drop-and-add that would lose data).
- **`POST /api/movies/searches`, in `Features/Movies/RecordSearch`:** trending is shown to clients as movies, so both trending slices live in the Movies area and share `MovieMapper`'s image-URL logic. The request is a positional record validated with DataAnnotations (term required and at most 100 characters, movie id positive, poster path must look like `/name.jpg` or `/name.png`); success is `204 No Content`.
- **Normalized terms and an atomic upsert:** the term is trimmed and lowercased with `ToLowerInvariant` so `"The Batman "` and `"the batman"` count together. The handler first runs `ExecuteUpdateAsync` (a single `UPDATE ... SET "Count" = "Count" + 1`, so concurrent requests can't overwrite each other's count); if no row was updated it inserts one. If two requests insert the same new term at once, the unique index rejects the second; that one exception (Postgres `23505`, matched with an exception filter) is caught, the change tracker cleared, and the increment retried. Any other database error still propagates.
- **`GET /api/movies/trending`, in `Features/Movies/GetTrendingMovies`:** returns the top 5 search metrics by count as `TrendingMovie` (movie id, search term, poster URL). The query is read-only, so it runs with `AsNoTracking()`; ties are broken by search term so the order is deterministic. Poster URLs are built with `MovieMapper.ToPosterUrl`, which shares one private rule ("missing path means `null`") with the search results' poster and backdrop URLs.
- **Alternative considered:** recording inside the search endpoint (one request, the server already has the top result, the client can't fake it). Rejected because of the GET side effect and because a database failure would then have to be kept from breaking search.
