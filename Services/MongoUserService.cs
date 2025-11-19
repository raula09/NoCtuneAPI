using MongoDB.Driver;
using NoctuneAuthApi.Models;

namespace NoctuneAuthApi.Services;

public class MongoUserService
{
    private readonly IMongoCollection<User> _users;

    public MongoUserService(string mongoUri, string? dbName)
    {
        if (string.IsNullOrWhiteSpace(mongoUri))
            throw new ArgumentException("MongoDB connection string is missing.", nameof(mongoUri));

        if (string.IsNullOrWhiteSpace(dbName))
            dbName = "Noctune";

        var client = new MongoClient(mongoUri);
        var db = client.GetDatabase(dbName);
        _users = db.GetCollection<User>("users");
    }
public async Task<User?> GetByVerificationCodeAsync(string code)
    => await _users.Find(x => x.VerificationCode == code).FirstOrDefaultAsync();

public async Task UpdateAsync(User user)
    => await _users.ReplaceOneAsync(x => x.Id == user.Id, user);

    public async Task<User?> GetByEmailAsync(string email)
        => await _users.Find(x => x.Email == email).FirstOrDefaultAsync();

    public async Task CreateAsync(User user)
        => await _users.InsertOneAsync(user);
}
