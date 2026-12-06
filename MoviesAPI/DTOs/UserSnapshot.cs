namespace MoviesAPI.DTOs
{
    // Auth0 user snapshot, updated on each login
    public class UserSnapshot
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string? Name { get; set; }
        public string? Email { get; set; }
        public string? Roles { get; set; }
        public DateTime FirstLoginAt { get; set; }
        public DateTime LastLoginAt { get; set; }
    }
}
