using System.Data;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using MoviesAPI.DTOs;

namespace MoviesAPI.Controllers
{
    // Read-only movie data for the public site, queried straight from the MoviesAdmin database with
    // Dapper (plain SQL mapped onto the DTOs) instead of Entity Framework.
    [Route("api/[controller]")]
    [ApiController]
    public class MoviesController : ControllerBase
    {
        private readonly IDbConnection _db;
        private readonly string? _adminBaseUrl;

        public MoviesController(IDbConnection db, IConfiguration configuration)
        {
            _db = db;
            // Posters uploaded to the admin app's wwwroot are stored as relative paths
            // ("images/movies/x.jpg"), so they need the admin app's address in front.
            _adminBaseUrl = configuration["AdminApp:BaseUrl"]?.TrimEnd('/');
        }

        // Movie columns plus its lookups, trailer and published review stats. Each SELECT block after
        // the first starts with an Id column; Dapper splits the row there (splitOn) and maps each block
        // onto its own DTO. Director and Studio are LEFT JOINs, so their blocks come back null when the
        // movie has none.
        private const string MovieColumns = @"m.Id, m.Title, m.Synopsis, m.ReleaseDate, m.RuntimeMinutes,
                       m.PosterImagePath, m.PosterUrl,
                       t.YouTubeUrl AS TrailerUrl,
                       ROUND(rv.AverageRating, 1) AS AverageRating,
                       ISNULL(rv.ReviewCount, 0) AS ReviewCount,
                       g.Id, g.Name,
                       ar.Id, ar.Name, ar.Description,
                       d.Id, d.Name, d.Bio,
                       s.Id, s.Name";

        private const string MovieJoins = @"FROM Movies m
                INNER JOIN Genres g ON m.GenreId = g.Id
                INNER JOIN AudienceRatings ar ON m.AudienceRatingId = ar.Id
                LEFT JOIN Directors d ON m.DirectorId = d.Id
                LEFT JOIN Studios s ON m.StudioId = s.Id
                LEFT JOIN Trailers t ON t.MovieId = m.Id
                LEFT JOIN (
                    SELECT MovieId, AVG(CAST(Rating AS float)) AS AverageRating, COUNT(*) AS ReviewCount
                    FROM Reviews
                    WHERE IsPublished = 1
                    GROUP BY MovieId
                ) rv ON rv.MovieId = m.Id";

        // GET /api/movies
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Movie>>> GetAllMovies()
        {
            var sql = $@"SELECT {MovieColumns}
                {MovieJoins}
                ORDER BY m.ReleaseDate DESC, m.Title";

            // <Table 1, Table 2, ..., Output>
            var movies = await _db.QueryAsync<Movie, Genre, AudienceRating, Director, Studio, Movie>(
                sql,
                (movie, genre, audienceRating, director, studio) =>
                {
                    movie.Genre = genre;
                    movie.AudienceRating = audienceRating;
                    movie.Director = director;
                    movie.Studio = studio;
                    movie.PosterImageUrl = ResolvePoster(movie);
                    return movie;
                },
                splitOn: "Id,Id,Id,Id");

            return Ok(movies);
        }

        // GET /api/movies/{id}
        // One movie with its published reviews (drafts are never returned), each with the name of the
        // critic who wrote it. 404 when no movie has that id.
        [HttpGet("{id:int}")]
        public async Task<ActionResult<Movie>> GetMovieById(int id)
        {
            // One row per published review, or a single row with NULL review columns when the movie
            // has none. IsPublished is in the JOIN (not the WHERE) so a movie without published
            // reviews still comes back. The review block starts at r.Id; the creator block at Name,
            // which falls back to the name saved on the review if the critic has no UserSnapshot row.
            var sql = $@"SELECT {MovieColumns},
                       r.Id, r.MovieId, r.Rating, r.Text, r.CreatedAt, r.PublishedAt,
                       COALESCE(u.Name, r.CriticName) AS Name
                {MovieJoins}
                LEFT JOIN Reviews r ON r.MovieId = m.Id AND r.IsPublished = 1
                LEFT JOIN UserSnapshot u ON u.UserId = r.CreatedBy
                WHERE m.Id = @Id
                ORDER BY r.PublishedAt DESC, r.Id DESC";

            Movie? result = null;

            // The movie columns repeat on every row, so the movie is built from the first row only and
            // each row adds its review.
            await _db.QueryAsync<Movie, Genre, AudienceRating, Director, Studio, Review, User, Movie>(
                sql,
                (movie, genre, audienceRating, director, studio, review, user) =>
                {
                    if (result is null)
                    {
                        result = movie;
                        result.Genre = genre;
                        result.AudienceRating = audienceRating;
                        result.Director = director;
                        result.Studio = studio;
                        result.PosterImageUrl = ResolvePoster(movie);
                        result.Reviews = new List<Review>();
                    }

                    if (review is not null)
                    {
                        review.User = user;
                        result.Reviews!.Add(review);
                    }

                    return result;
                },
                new { Id = id },
                splitOn: "Id,Id,Id,Id,Id,Name");

            if (result is null)
            {
                return NotFound();
            }

            return Ok(result);
        }

        // GET /api/movies/{id}/reviews
        // Just the reviews of one movie: every published review (drafts are never returned), newest
        // first, each with the creator's name. An empty array when the movie has none; 404 when no
        // movie has that id.
        [HttpGet("{id:int}/reviews")]
        public async Task<ActionResult<IEnumerable<Review>>> GetMovieReviews(int id)
        {
            var movieExists = await _db.ExecuteScalarAsync<bool>(
                "SELECT CASE WHEN EXISTS (SELECT 1 FROM Movies WHERE Id = @Id) THEN 1 ELSE 0 END", new { Id = id });
            if (!movieExists)
            {
                return NotFound();
            }

            var sql = @"SELECT r.Id, r.MovieId, r.Rating, r.Text, r.CreatedAt, r.PublishedAt,
                       COALESCE(u.Name, r.CriticName) AS Name
                FROM Reviews r
                LEFT JOIN UserSnapshot u ON u.UserId = r.CreatedBy
                WHERE r.MovieId = @Id AND r.IsPublished = 1
                ORDER BY r.PublishedAt DESC, r.Id DESC";

            // <Table 1, Table 2, Output>: the review columns, then the creator block starting at Name.
            var reviews = await _db.QueryAsync<Review, User, Review>(
                sql,
                (review, user) =>
                {
                    review.User = user;
                    return review;
                },
                new { Id = id },
                splitOn: "Name");

            return Ok(reviews);
        }

        // Same order as the admin app's MoviePosterResolver: uploaded file first, then the external
        // PosterUrl. Blob uploads are already absolute URLs; wwwroot uploads are relative.
        private string? ResolvePoster(Movie movie)
        {
            if (!string.IsNullOrWhiteSpace(movie.PosterImagePath))
            {
                if (Uri.IsWellFormedUriString(movie.PosterImagePath, UriKind.Absolute) || _adminBaseUrl is null)
                {
                    return movie.PosterImagePath;
                }
                return $"{_adminBaseUrl}/{movie.PosterImagePath.TrimStart('/')}";
            }

            return string.IsNullOrWhiteSpace(movie.PosterUrl) ? null : movie.PosterUrl;
        }
    }
}
