using Pressing.Core.Options;
using Pressing.Core.Services;

namespace Pressing.Api.Infrastructure;

public static class PhotoServiceCollectionExtensions
{
    /// <summary>
    /// Photos d'articles : dossier PRESSING_PHOTOS_PATH (défaut : « Photos » dans le dossier de données), 5 Mo et
    /// 10 photos par article au maximum.
    /// </summary>
    public static IServiceCollection AddItemPhotos(this IServiceCollection services, string dataDirectory)
    {
        string? configured = Environment.GetEnvironmentVariable("PRESSING_PHOTOS_PATH");
        string root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Path.GetFullPath(dataDirectory), "Photos")
            : Path.GetFullPath(configured.Trim());

        services.AddSingleton(new PhotoOptions { RootPath = root });
        services.AddScoped<PhotoService>();
        return services;
    }
}
