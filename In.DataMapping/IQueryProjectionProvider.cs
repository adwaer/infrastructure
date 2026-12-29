using System.Linq;

namespace In.DataMapping
{
    public interface IQueryProjectionProvider
    {
        IQueryable<TResult> Project<TResult>(IQueryable source);
    }
}
