using System.Data;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using MoviesAPI.DTOs;

namespace MoviesAPI.Controllers
{
    // Read-only movie data via Dapper, MoviesAdmin database
    [Route("api/[controller]")]
    [ApiController]
    public class MoviesController : ControllerBase
    {
        private readonly IDbConnection _db;
        private readonly string? _adminBaseUrl;

        public MoviesController(IDbConnection db, IConfiguration configuration)
        {
            _db = db;
            // Base for relative wwwroot poster paths
            _adminBaseUrl = configuration["AdminApp:BaseUrl"]?.TrimEnd('/');
        }

        // Movie + lookups, trailer, review stats; Dapper splitOn per block, Director/Studio nullable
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

        // GET /api/movies/{id}: movie + published reviews; 404 if missing
        [HttpGet("{id:int}")]
        public async Task<ActionResult<Movie>> GetMovieById(int id)
        {
            // One row per published review; IsPublished in JOIN keeps review-less movies
            // Critic name: snapshot, else saved name; never an email
            var sql = $@"SELECT {MovieColumns},
                       r.Id, r.MovieId, r.Rating, r.Text, r.CreatedAt, r.PublishedAt,
                       COALESCE(CASE WHEN u.Name NOT LIKE '%@%' THEN u.Name END,
                                CASE WHEN r.CriticName NOT LIKE '%@%' THEN r.CriticName END) AS Name
                {MovieJoins}
                LEFT JOIN Reviews r ON r.MovieId = m.Id AND r.IsPublished = 1
                LEFT JOIN UserSnapshot u ON u.UserId = r.CreatedBy
                WHERE m.Id = @Id
                ORDER BY r.PublishedAt DESC, r.Id DESC";

            Movie? result = null;

            // Movie from first row, reviews from each row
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

        // GET /api/movies/{id}/reviews: published reviews, newest first; 404 if missing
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
                       COALESCE(CASE WHEN u.Name NOT LIKE '%@%' THEN u.Name END,
                                CASE WHEN r.CriticName NOT LIKE '%@%' THEN r.CriticName END) AS Name
                FROM Reviews r
                LEFT JOIN UserSnapshot u ON u.UserId = r.CreatedBy
                WHERE r.MovieId = @Id AND r.IsPublished = 1
                ORDER BY r.PublishedAt DESC, r.Id DESC";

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

        // Uploaded file, else external PosterUrl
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
