using System.Text.Json.Serialization;

namespace MoviesAPI.DTOs
{
    // Movie for GET /api/movies and /api/movies/{id}
    public class Movie
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Synopsis { get; set; }
        public DateTime ReleaseDate { get; set; }
        public int? RuntimeMinutes { get; set; }

        // Display poster, resolved by MoviesController
        public string? PosterImageUrl { get; set; }

        // Raw poster columns, not serialized
        [JsonIgnore]
        public string? PosterImagePath { get; set; }
        [JsonIgnore]
        public string? PosterUrl { get; set; }

        public string? TrailerUrl { get; set; }

        // Published review average (0-5), null if none
        public double? AverageRating { get; set; }
        public int ReviewCount { get; set; }

        public Genre Genre { get; set; } = null!;
        public AudienceRating AudienceRating { get; set; } = null!;
        // Optional
        public Director? Director { get; set; }
        public Studio? Studio { get; set; }

        // Published reviews, newest first; /api/movies/{id} only
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<Review>? Reviews { get; set; }
    }
}
