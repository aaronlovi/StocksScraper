using InnoAndLogic.Scoring.Data.Fx;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Stocks.Persistence.Database;
using Stocks.Persistence.Database.Migrations;
using Stocks.Persistence.Services;
using Stocks.Persistence.Services.Scoring;
using Stocks.WebApi.Endpoints;
using Stocks.WebApi.Services;

namespace Stocks.WebApi;

public class Program {
    public static void Main(string[] args) {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        _ = builder.Services.AddSingleton<PostgresExecutor>();
        _ = builder.Services.AddSingleton<DbMigrations>();

        string? connectionString = builder.Configuration.GetConnectionString(DbmService.StocksDataConnectionStringName);
        if (connectionString is not null) {
            _ = builder.Services.AddSingleton<IDbmService, DbmService>();
            _ = builder.Services.AddSingleton<StatementDataService>();
            // The shared scoring core's FX rates for the live company score (E6b), on their own data source
            _ = builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            _ = builder.Services.AddSingleton<IFxRateReader>(p => new FxRateReader(
                p.GetRequiredService<NpgsqlDataSource>(), ScoringCoreRunner.EvaluationRules.MaxFxRateLagDays));
            _ = builder.Services.AddSingleton<ScoringService>();
            _ = builder.Services.AddSingleton<MoatScoringService>();
            _ = builder.Services.AddSingleton<InvestmentReturnReportService>();
            _ = builder.Services.AddSingleton<GrahamBacktestService>();
            _ = builder.Services.AddSingleton<PortfolioAdvisorService>();
            _ = builder.Services.AddSingleton<TypeaheadTrieService>();
            _ = builder.Services.AddHostedService(sp => sp.GetRequiredService<TypeaheadTrieService>());
        }

        _ = builder.Services.AddCors(options => {
            options.AddDefaultPolicy(policy => {
                _ = policy
                    .WithOrigins("http://localhost:4201")
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });

        WebApplication app = builder.Build();

        _ = app.UseCors();

        _ = app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" }));

        app.MapCompanyEndpoints();
        app.MapSubmissionEndpoints();
        app.MapSearchEndpoints();
        app.MapDashboardEndpoints();
        app.MapStatementEndpoints();
        app.MapTypeaheadEndpoints();
        app.MapScoringEndpoints();
        app.MapReportEndpoints();
        app.MapMoatScoringEndpoints();
        app.MapMoatReportEndpoints();
        app.MapGrahamReturnsEndpoints();
        app.MapGrahamBacktestEndpoints();
        app.MapPortfolioAdvisorEndpoints();
        app.MapBuffettReturnsEndpoints();

        app.Run();
    }
}
