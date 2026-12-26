using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Persistence;

public sealed class FactoryMindDbContext(DbContextOptions<FactoryMindDbContext> options)
    : DbContext(options);
