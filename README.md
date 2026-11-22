# Reelbox API: Movies Public API (ASP.NET Core Web API)

**Live API:** [reelbox-api-0350f5.azurewebsites.net/api/movies](https://reelbox-api-0350f5.azurewebsites.net/api/movies)\
**Live Reelbox Studio (admin + critic portal):** [reelbox-studio-0350f5.azurewebsites.net](https://reelbox-studio-0350f5.azurewebsites.net)

**Course:** INET2005 - Web Application Programming I\
**Instructor:** Michael Trumbull, Nova Scotia Community College\
**Admin app repository:** [bakuncwa/MoviesAdmin](https://github.com/bakuncwa/MoviesAdmin)

## Project Description

**Reelbox** is a Letterboxd-style movie logging and review site. **Reelbox Studio** ([MoviesAdmin](https://github.com/bakuncwa/MoviesAdmin)) is its back office, an ASP.NET Core MVC staff portal where administrators manage movie data and critics draft and publish reviews. **Reelbox API** (this repository, project name `MoviesAPI`) is the public, read-only face of the same data. It's an ASP.NET Core Web API (controllers) that reads the MoviesAdmin database with Dapper and serves movies and their published reviews as JSON to the React public site (Sprint 4).

The API has no login and never returns draft reviews, emails or Auth0 user ids.

## Sprint 3 Requirements

| # | Requirement | How it's met |
| --- | --- | --- |
| 15 | The admin app stores the user's name and email | Done in [MoviesAdmin](https://github.com/bakuncwa/MoviesAdmin): `UserSnapshotService` adds or updates the user's `UserSnapshot` row (Auth0 user id, name, email, roles, first/last login) each time they log in |
| 16 | Endpoint to get all movies | `GET /api/movies`: every movie, newest release first, with genre, audience rating, director, studio, poster URL, trailer, and published review count and average |
| 17 | Endpoint to get a movie by id, with its published reviews and each creator's name | `GET /api/movies/{id}`: the same movie fields plus `reviews` (published only, newest first), each with `user.name` from the `UserSnapshot` table. Returns 404 for an unknown id |
| Stretch | Deploy the admin app and API to Azure | Both run on Azure App Service (Linux, .NET 10) against Azure SQL Database, with posters in Azure Blob Storage (links above) |

## Endpoints

| Method | Route | Returns |
| --- | --- | --- |
| GET | `/api/movies` | `200` with an array of movies (no `reviews` field) |
| GET | `/api/movies/{id}` | `200` with one movie and its `reviews` array (empty when it has none), or `404` |
| GET | `/api/movies/{id}/reviews` | `200` with just that movie's published reviews (newest first, each with `user.name`), `[]` when it has none, or `404` |
| GET | `/api/usersnapshots` | Development only (`404` elsewhere): every `UserSnapshot` row, for checking requirement 15 locally |
| GET | `/openapi/v1.json` | Development only: OpenAPI document |

Example: `GET /api/movies/1` (abridged: `synopsis` and `trailerUrl` left out, review text shortened)

```json
{
  "id": 1,
  "title": "Pride & Prejudice",
  "releaseDate": "2005-09-16T00:00:00",
  "runtimeMinutes": 129,
  "posterImageUrl": "https://image.tmdb.org/t/p/w500/...jpg",
  "averageRating": 5,
  "reviewCount": 1,
  "genre": { "id": 6, "name": "Romance" },
  "audienceRating": { "id": 2, "name": "PG", "description": "Parental Guidance Suggested" },
  "director": { "id": 1, "name": "Joe Wright", "bio": "Director of Pride & Prejudice (2005), produced by Working Title Films." },
  "studio": { "id": 1, "name": "Working Title Films" },
  "reviews": [
    {
      "id": 1,
      "movieId": 1,
      "rating": 5.0,
      "text": "<p>...</p>",
      "createdAt": "2026-11-08T01:52:19.6445773",
      "publishedAt": "2026-11-08T01:52:19.6448214",
      "user": { "name": "ava.critic@reelbox.com" }
    }
  ]
}
```

`text` is the review's rich-text HTML, sanitized by the admin app when the review is saved. `posterImageUrl` is the uploaded poster (Blob Storage) if there is one, otherwise the external poster URL, otherwise `null`.

## How the by-id query works

`MoviesController.GetMovieById` runs one SQL query and maps it with Dapper multi-mapping (`QueryAsync<Movie, Genre, AudienceRating, Director, Studio, Review, User, Movie>`, `splitOn: "Id,Id,Id,Id,Id,Name"`):

```sql
LEFT JOIN Reviews r ON r.MovieId = m.Id AND r.IsPublished = 1
LEFT JOIN UserSnapshot u ON u.UserId = r.CreatedBy
WHERE m.Id = @Id
```

- The query returns one row per published review. The movie is built from the first row, and each row adds its review.
- `IsPublished = 1` is in the JOIN, not the WHERE clause, so a movie with no published reviews still returns one row (with `reviews: []`) and doesn't become a 404.
- The creator's name is `COALESCE(u.Name, r.CriticName)`, so a review written before its critic had a `UserSnapshot` row still has a name.

## Technology Stack

| Category | Technology | Purpose |
| --- | --- | --- |
| Framework | ASP.NET Core Web API (.NET 10, controllers) | REST endpoints |
| Data access | Dapper + `Microsoft.Data.SqlClient` | Hand-written SQL mapped onto DTOs; no Entity Framework |
| Database | SQL Server 2022 in Docker (local), Azure SQL Database (deployed) | The MoviesAdmin database, which the admin app's EF Core migrations own |
| Hosting | Azure App Service (Linux, F1) | Shares the `reelbox-plan` App Service plan with the admin app |
| API testing | [Bruno](https://www.usebruno.com/) (`bruno/`) | Requests with tests for every endpoint |

## Running locally

The API reads the database the admin app creates, so set up and migrate [MoviesAdmin](https://github.com/bakuncwa/MoviesAdmin) first (Docker SQL Server and `dotnet ef database update`).

```bash
# Connection string to the same database (kept in user secrets, never in appsettings.json)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" \
  "Server=localhost,1433;Database=MoviesAdmin;User Id=sa;Password=<password>;TrustServerCertificate=True" \
  --project MoviesAPI

dotnet run --project MoviesAPI --launch-profile https   # https://localhost:7017/api/movies
```

| Setting | Purpose |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | MoviesAdmin database. User secrets in Development; the `ConnectionStrings__DefaultConnection` app setting on Azure |
| `AdminApp:BaseUrl` | Put in front of posters the admin app saved to its own `wwwroot` (relative paths), so they become absolute URLs |

## Testing with Bruno

Open the `bruno/` folder in Bruno, pick the **Local** or **Azure** environment (each sets `baseUrl` and `movieId`), and run the collection:

- **Movies / Get all movies**: 200, an array, and each movie has a title, genre and audience rating.
- **Movies / Get movie by id**: 200, the requested movie, and `reviews.length` equal to `reviewCount`. Each review is published and has a creator name.
- **Movies / Get movie by unknown id**: 404.
- **Movies / Get movie reviews**: 200, an array of the movie's published reviews, each with a creator name.
- **UserSnapshots / Get all user snapshots**: 200, with each row's name and email (Development only).

## Deployment (Azure)

| Resource | Name |
| --- | --- |
| Resource group | `rg-reelbox` |
| App Service plan | `reelbox-plan` (Linux, F1) |
| API web app | `reelbox-api-0350f5` |
| Studio (admin + critic) web app | `reelbox-studio-0350f5` |
| SQL | `reelbox-sql-0350f5-mex` / `MoviesAdmin` |
| Poster storage | `reelboxposters0350f5` (`posters` container) |

To redeploy the API:

```bash
dotnet publish MoviesAPI -c Release -o publish
(cd publish && zip -qr ../api.zip .)
az webapp deploy -g rg-reelbox -n reelbox-api-0350f5 --src-path api.zip --type zip
```
