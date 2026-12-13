namespace Mnema.Models.DTOs;

public record ConfigurationValidationResponseDto(bool Success, string? ErrorMessage = null);
