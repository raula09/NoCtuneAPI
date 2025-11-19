using MongoDB.Driver;
using MongoDB.Bson;
using NoctuneAuthApi.Models;

namespace NoctuneAuthApi.Services;

public class MongoPlaylistService
{
    private readonly IMongoCollection<Playlist> _playlists;

    public MongoPlaylistService(string mongoUri, string? dbName)
    {
        if (string.IsNullOrWhiteSpace(mongoUri))
            throw new ArgumentException("MongoDB connection string is missing.", nameof(mongoUri));
        
        if (string.IsNullOrWhiteSpace(dbName))
            dbName = "Noctune";

        var client = new MongoClient(mongoUri);
        var db = client.GetDatabase(dbName);
        _playlists = db.GetCollection<Playlist>("playlists");
    }

    public async Task<Playlist?> GetByIdAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return null;
        
        return await _playlists.Find(x => x.Id == id).FirstOrDefaultAsync();
    }

    public async Task<List<Playlist>> GetByUserIdAsync(string userId)
        => await _playlists.Find(x => x.UserId == userId).ToListAsync();

    public async Task<string> CreateAsync(Playlist playlist)
    {
        // Generate a new ObjectId if not set - THIS IS CRITICAL
        if (string.IsNullOrWhiteSpace(playlist.Id))
        {
            playlist.Id = ObjectId.GenerateNewId().ToString();
        }
        
        playlist.CreatedAt = DateTime.UtcNow;
        playlist.UpdatedAt = DateTime.UtcNow;
        
        await _playlists.InsertOneAsync(playlist);
        return playlist.Id;
    }

    public async Task UpdateAsync(Playlist playlist)
    {
        playlist.UpdatedAt = DateTime.UtcNow;
        await _playlists.ReplaceOneAsync(x => x.Id == playlist.Id, playlist);
    }

    public async Task DeleteAsync(string id)
        => await _playlists.DeleteOneAsync(x => x.Id == id);

    public async Task AddTrackAsync(string playlistId, string trackPath)
    {
        var playlist = await GetByIdAsync(playlistId);
        if (playlist == null) return;

        if (!playlist.TrackPaths.Contains(trackPath))
        {
            playlist.TrackPaths.Add(trackPath);
            await UpdateAsync(playlist);
        }
    }

    public async Task RemoveTrackAsync(string playlistId, string trackPath)
    {
        var playlist = await GetByIdAsync(playlistId);
        if (playlist == null) return;

        playlist.TrackPaths.Remove(trackPath);
        await UpdateAsync(playlist);
    }
}