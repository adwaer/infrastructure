using System.Linq;
using AutoMapper;
using AutoMapper.QueryableExtensions;

namespace In.DataMapping.Automapper
{
    internal sealed class AutoMapperQueryProjectionProvider(IConfigurationProvider configuration) : IQueryProjectionProvider
    {
        public IQueryable<TResult> Project<TResult>(IQueryable source) => source.ProjectTo<TResult>(configuration);
    }
}
