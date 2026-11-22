namespace MoviesAPI.DTOs
{
    // One published critic review, as GET /api/movies/{id} returns it inside its movie.
    public class Review
    {
        public int Id { get; set; }
        public int MovieId { get; set; }

        // 0 to 5 in half steps (e.g. 3.5).
        public decimal Rating { get; set; }

        // Review body. The admin app sanitizes this rich-text HTML before saving it.
        public string Text { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }
        public DateTime? PublishedAt { get; set; }

        // The critic who wrote it, from the admin app's UserSnapshot table.
        public User? User { get; set; }
    }
}
