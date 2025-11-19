using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NoctuneAuthApi.Models;

public class User
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("email")]
    public string Email { get; set; } = string.Empty;

    [BsonElement("passwordHash")]
    public string PasswordHash { get; set; } = string.Empty;

    [BsonElement("isVerified")]
    public bool IsVerified { get; set; }

    [BsonElement("verificationCode")]
    public string? VerificationCode { get; set; }
}