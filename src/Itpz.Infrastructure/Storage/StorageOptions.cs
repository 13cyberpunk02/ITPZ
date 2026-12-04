using FluentValidation;

namespace Itpz.Infrastructure.Storage;

/// <summary>Подключение к S3-совместимому хранилищу (SeaweedFS).</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>Адрес S3-шлюза, например http://seaweedfs:8333.</summary>
    public string ServiceUrl { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Bucket { get; set; } = "itpz";
}

internal sealed class StorageOptionsValidator : AbstractValidator<StorageOptions>
{
    public StorageOptionsValidator()
    {
        RuleFor(options => options.ServiceUrl).Must(url => Uri.TryCreate(url, UriKind.Absolute, out _)).WithMessage("Storage:ServiceUrl - нужен адрес S3, например http://seaweedfs:8333");
        RuleFor(options => options.AccessKey).NotEmpty().WithName("Storage:AccessKey");
        RuleFor(options => options.SecretKey).NotEmpty().WithName("Storage:SecretKey");
        RuleFor(options => options.Bucket).NotEmpty().Matches("^[a-z0-9][a-z0-9.-]{2,62}$").WithName("Storage:Bucket");
    }
}
