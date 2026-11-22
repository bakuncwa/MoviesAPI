namespace MoviesAPI.DTOs
{
    // The public part of a review creator's UserSnapshot row: only the display name, never the
    // email or Auth0 id.
    public class User
    {
        public string Name { get; set; } = string.Empty;
    }
}
