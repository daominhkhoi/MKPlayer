using System.Diagnostics;
using System.Windows;

namespace MKPlayer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Rebrand: move NEXUS Player data once, before anything opens the database.
        if (AppPaths.Override is null)
        {
            var result = DataMigration.Run(AppPaths.LegacyData, AppPaths.DefaultData);
            Trace.TraceInformation("Data migration: {0} {1}", result.Status, result.Message);
            if (result.Status == "failed") AppPaths.Data = AppPaths.LegacyData;
            if (result.Status is "migrated" or "failed") AppPaths.MigrationNotice = result.Message;
        }
        base.OnStartup(e);
    }
}
