namespace Shared.AiContent;

/// <summary>
/// Подготовленное визуальное вложение (фото или стоп-кадр видео) для мультимодального запроса
/// </summary>
/// <param name="IsVideoPreview"></param>
/// <param name="VideoIndex"></param>
/// <param name="DataUrl"></param>
public sealed record AiMediaAttachment(bool IsVideoPreview, int VideoIndex, string DataUrl);
