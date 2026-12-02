using GameBackendAPI.Entities;

namespace GameBackendAPI.Services
{
    public interface IAuthTokenService
    {
        public string CreateToken(PlayerEntity player);
    }
}
