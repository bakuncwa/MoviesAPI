namespace MoviesAPI.DTOs
{
    // Published critic review
    public class Review
    {
        public int Id { get; set; }
        public int MovieId { get; set; }

        // 0-5, half steps
        public decimal Rating { get; set; }

        // Sanitized rich-text HTML
        public string Text { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }
        public DateTime? PublishedAt { get; set; }

        // Critic, from UserSnapshot
        public User? User { get; set; }
    }
}
