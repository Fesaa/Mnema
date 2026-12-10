using System.Threading.Tasks;

namespace Mnema.API.Auth;

public interface IPasswordService
{
    string HashPassword(string password);
    Task<bool> VerifyHashedPassword(string password);
}
