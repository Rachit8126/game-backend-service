using System.ComponentModel.DataAnnotations;

namespace GameBackendAPI.Security.Admin
{
    public class AdminSettings
    {
        [Required, MinLength(16)]
        public required string ApiKey { get; set; }
    }
}
