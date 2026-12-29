using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using In.DataMapping;
using In.DataAccess.Queries;
using In.DataAccess.Entity.Abstract;
using In.DataAccess.Repository.Abstract;
using In.Specifications;

namespace In.DataAccess.Mongo
{
	public class MongoGenericQueryBuilder<TSource> : MongoGenericQuery<TSource>, IGenericQueryBuilder<TSource>
		where TSource : class, IHasKey
	{
		private readonly IQueryProjectionProvider _mapperConfiguration;

		private MongoGenericQueryBuilder(IQueryable<TSource> queryable, IQueryProjectionProvider mapperConfigurationProvider)
			: base(queryable)
		{
			_mapperConfiguration = mapperConfigurationProvider;
		}

		[SuppressMessage("ReSharper", "UnusedMember.Global")]
		public MongoGenericQueryBuilder(ISimpleQueryProvider linqProvider, IQueryProjectionProvider mapperConfigurationProvider)
			: base(linqProvider.GetQuery<TSource>())
		{
			_mapperConfiguration = mapperConfigurationProvider;
		}

		public IGenericQuery<TDest> ProjectTo<TDest>()
			where TDest : class
		{
			return new MongoGenericQuery<TDest>(_mapperConfiguration.Project<TDest>(Queryable));
		}

		public IGenericQueryBuilder<TDest> SwitchEntity<TDest>(Expression<Func<TSource, TDest>> switchExpression)
			where TDest : class, IHasKey
		{
			var queryable = Queryable.Select(switchExpression);
			return new MongoGenericQueryBuilder<TDest>(queryable, _mapperConfiguration);
		}

		public IGenericQuery<TDest> Select<TDest>(Expression<Func<TSource, TDest>> selector)
		{
			var queryable = Queryable.Select(selector);
			return new MongoGenericQuery<TDest>(queryable);
		}

		public IGenericQueryBuilder<TSource> Where(Specification<TSource> specification)
		{
			Queryable = Queryable.Where(specification);
			return this;
		}

		public IGenericQueryBuilder<TSource> OrderBy<TKey>(Expression<Func<TSource, TKey>> keySelector,
			bool descending = false)
		{
			Queryable = descending ? Queryable.OrderByDescending(keySelector) : Queryable.OrderBy(keySelector);
			return this;
		}

		public IGenericQueryBuilder<TSource> ThenBy<TKey>(Expression<Func<TSource, TKey>> keySelector,
			bool descending = false)
		{
			var ordered = (IOrderedQueryable<TSource>) Queryable;
			Queryable = descending ? ordered.ThenByDescending(keySelector) : ordered.ThenBy(keySelector);
			return this;
		}

		public IGenericQueryBuilder<TResult> OfType<TResult>()
			where TResult : class, TSource
		{
			var queryable = Queryable.OfType<TResult>();
			return new MongoGenericQueryBuilder<TResult>(queryable, _mapperConfiguration);
		}

	}
}