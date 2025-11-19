namespace NoctuneAuthApi.Dtos;

public class CreatePlaylistRequest
{
    public string Name { get; set; }
    public string? Description { get; set; }
}

public class UpdatePlaylistRequest
{
    public string Name { get; set; }
    public string? Description { get; set; }
}

public class AddToPlaylistRequest
{
    public string PlaylistId { get; set; }
    public string TrackPath { get; set; }
}

public class PlaylistResponse
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string? Description { get; set; }
    public List<string> TrackPaths { get; set; }
    public int TrackCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsFavorite { get; set; }
}