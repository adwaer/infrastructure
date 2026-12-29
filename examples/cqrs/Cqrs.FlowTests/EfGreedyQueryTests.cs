using In.DataAccess.EfCore.Config;
using In.DataAccess.EfCore.Implementations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cqrs.FlowTests;

public sealed class EfGreedyQueryTests
{
    [Fact]
    public async Task ModelNavigationsIncludeSiblingsAndStopSelfReferencingCycles()
    {
        var options = new DbContextOptionsBuilder<TreeContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        await using (var seed = new TreeContext(options))
        {
            seed.Add(new Node
            {
                Id = 1,
                Children = { new Node { Id = 2, Children = { new Node { Id = 3 } } } },
                FirstLabel = new Label { Id = 1 },
                SecondLabel = new Label { Id = 2 }
            });
            await seed.SaveChangesAsync();
        }
        await using var db = new TreeContext(options);
        var query = new EfGreedyQueryProvider(db).GetQuery<Node>();
        var root = await query.SingleAsync(node => node.Id == 1);
        Assert.Equal(2, Assert.Single(root.Children).Id);
        Assert.Empty(root.Children.Single().Children);
        Assert.Equal(1, root.FirstLabel.Id);
        Assert.Equal(2, root.SecondLabel.Id);
        Assert.NotNull(db.Nodes.IncludeAllRecursively(db.Model, maxDepth: 0));
    }

    public sealed class TreeContext(DbContextOptions<TreeContext> options) : DbContext(options)
    {
        public DbSet<Node> Nodes => Set<Node>();
        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<Node>().HasMany(node => node.Children).WithOne().HasForeignKey(node => node.ParentId);
            model.Entity<Node>().HasOne(node => node.FirstLabel).WithMany().HasForeignKey(node => node.FirstLabelId);
            model.Entity<Node>().HasOne(node => node.SecondLabel).WithMany().HasForeignKey(node => node.SecondLabelId);
        }
    }

    public sealed class Node
    {
        public int Id { get; set; }
        public int? ParentId { get; set; }
        public List<Node> Children { get; set; } = new();
        public int? FirstLabelId { get; set; }
        public Label FirstLabel { get; set; }
        public int? SecondLabelId { get; set; }
        public Label SecondLabel { get; set; }
    }

    public sealed class Label { public int Id { get; set; } }
}
