using MongoDB.Driver;

namespace In.DataAccess.Mongo;

internal static class MongoCollections
{
    internal static IMongoCollection<T> Collection<T>(this IMongoDatabase database) =>
        database.GetCollection<T>(typeof(T).Name);
}
