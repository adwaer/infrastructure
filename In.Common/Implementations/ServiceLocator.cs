using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;

namespace In.Common.Implementations
{
    public class ServiceLocator : IDiScope
    {
        private readonly IServiceProvider _serviceProvider;

        public ServiceLocator(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public TSvc Resolve<TSvc>() => _serviceProvider.GetService<TSvc>();

        public object Resolve(Type type) => _serviceProvider.GetService(type);

        public IEnumerable<T> ResolveAll<T>() => _serviceProvider.GetServices<T>();
    }
}
