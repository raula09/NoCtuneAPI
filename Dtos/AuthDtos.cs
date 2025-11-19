namespace NoctuneAuthApi.Dtos;

public class RegisterRequest
{
    public string Email { get; set; }
    public string Password { get; set; }
}

public class LoginRequest
{
    public string Email { get; set; }
    public string Password { get; set; }
}

public class LoginResponse
{
    public string Token { get; set; }
    public string Email { get; set; }
}
public class VerifyRequest
{
    public string Code { get; set; }
}
