using System.Security.Cryptography;
using System.Text;

namespace TextQuestEngine.Stories.Loading;

/// <summary>
/// Преобразование строкового id истории в стабильный <see cref="Guid"/>:
/// валидный GUID используется как есть, иначе — детерминированный Guid (MD5 от строки),
/// чтобы id был стабилен между загрузками. Общий хелпер JSON-загрузчика и парсера .story.
/// </summary>
internal static class StoryIds
{
    /// <summary>Резолвит строковый id в Guid.</summary>
    public static Guid Resolve(string id)
        => Guid.TryParse(id, out var guid)
            ? guid
            : new Guid(MD5.HashData(Encoding.UTF8.GetBytes(id)));
}
