using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace MFAAvalonia.Helper;

public static class AppPaths
{
    private const string DefaultProjectName = "MFAAvalonia";

    private static bool _initialized;

    public static string InstallRoot => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static string DataRoot { get; private set; } = InstallRoot;
    public static string UserDataRoot { get; private set; } = InstallRoot;
    public static string ConfigDirectory => Path.Combine(UserDataRoot, "config");
    public static string InstancesDirectory => Path.Combine(ConfigDirectory, "instances");
    public static string ResourceDirectory => Path.Combine(DataRoot, "resource");
    public static string AgentDirectory => Path.Combine(DataRoot, "agent");
    public static string LogsDirectory => Path.Combine(UserDataRoot, "logs");
    public static string TempDirectory => Path.Combine(UserDataRoot, "temp");
    public static string TempResourceDirectory => Path.Combine(TempDirectory, "temp_res");
    public static string TempResourceUpdateDirectory => Path.Combine(TempDirectory, "temp_resource_update");
    public static string TempMfaDirectory => Path.Combine(TempDirectory, "temp_mfa");
    public static string TempMaaFwDirectory => Path.Combine(TempDirectory, "temp_maafw");
    public static string InterfaceJsonPath => Path.Combine(DataRoot, "interface.json");
    public static string InterfaceJsoncPath => Path.Combine(DataRoot, "interface.jsonc");
    public static string GlobalConfigPath => Path.Combine(Path.GetDirectoryName(ConfigDirectory) ?? InstallRoot, "appsettings.json");
    public static string ChangesPath => Path.Combine(DataRoot, "changes.json");
    public static string BackupDirectory => Path.Combine(UserDataRoot, "backup");
    public static bool IsUsingIndependentDataRoot => !string.Equals(DataRoot, InstallRoot, StringComparison.OrdinalIgnoreCase);
    public static bool IsUsingLocalConfigDirectory => string.Equals(
        ConfigDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
        Path.Combine(InstallRoot, "config").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
        StringComparison.OrdinalIgnoreCase);

    public static void Initialize()
    {
        if (_initialized)
            return;

        DataRoot = InstallRoot;
        UserDataRoot = ResolveUserDataRoot();

        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(InstancesDirectory);
        Directory.CreateDirectory(ResourceDirectory);
        Directory.CreateDirectory(AgentDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(TempDirectory);
        Directory.CreateDirectory(BackupDirectory);

        LogInitializationStatus();

        _initialized = true;
    }

    private static string ResolveUserDataRoot()
    {
        if (!OperatingSystem.IsLinux())
            return InstallRoot;

        var dataHome = GetLinuxDataHome();
        if (dataHome == null)
            return FallbackUserDataRoot("无法获取有效的 HOME 环境变量");

        var interfacePath = GetInterfacePath();
        if (interfacePath == null)
            return Path.Combine(dataHome, DefaultProjectName);

        var projectName = ReadProjectName(interfacePath, out var error);
        if (projectName == null)
            return FallbackUserDataRoot(error!);
        if (!IsValidProjectName(projectName))
            return FallbackUserDataRoot($"{Path.GetFileName(interfacePath)} 的项目名不是有效的目录名");

        return Path.Combine(dataHome, projectName);
    }

    private static string FallbackUserDataRoot(string reason)
    {
        LoggerHelper.Warning($"无法解析 Linux 用户数据目录，回退到安装目录：{reason}");
        return InstallRoot;
    }

    private static string? GetLinuxDataHome()
    {
        var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrEmpty(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome))
            return xdgDataHome;

        var home = Environment.GetEnvironmentVariable("HOME");
        return !string.IsNullOrEmpty(home) && Path.IsPathFullyQualified(home)
            ? Path.Combine(home, ".local", "share")
            : null;
    }

    private static string? GetInterfacePath()
    {
        if (File.Exists(InterfaceJsoncPath))
            return InterfaceJsoncPath;
        return File.Exists(InterfaceJsonPath) ? InterfaceJsonPath : null;
    }

    private static string? ReadProjectName(string interfacePath, out string? error)
    {
        error = null;
        try
        {
            using var reader = new JsonTextReader(File.OpenText(interfacePath))
            {
                DateParseHandling = DateParseHandling.None
            };
            if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
            {
                error = $"解析 {Path.GetFileName(interfacePath)} 失败：根节点不是对象";
                return null;
            }

            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndObject)
                    break;
                if (reader.TokenType != JsonToken.PropertyName)
                    continue;

                var isName = string.Equals((string?)reader.Value, "name", StringComparison.Ordinal);
                if (!reader.Read())
                    break;
                if (isName)
                    return reader.TokenType == JsonToken.String ? (string?)reader.Value : DefaultProjectName;
                if (reader.TokenType is JsonToken.StartObject or JsonToken.StartArray)
                    reader.Skip();
            }

            return DefaultProjectName;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            error = $"解析 {Path.GetFileName(interfacePath)} 失败：{ex.Message}";
            return null;
        }
    }

    private static bool IsValidProjectName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not "." and not ".."
        && name.Trim().Length == name.Length
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOf(Path.DirectorySeparatorChar) < 0
        && name.IndexOf(Path.AltDirectorySeparatorChar) < 0;

    private static void LogInitializationStatus()
    {
        try
        {
            LoggerHelper.Info($"应用安装目录：{InstallRoot}");
            LoggerHelper.Info($"应用数据目录：{DataRoot}");
            LoggerHelper.Info($"用户数据目录：{UserDataRoot}");
            LoggerHelper.Info($"是否使用独立数据目录：{IsUsingIndependentDataRoot}");
            LoggerHelper.Info($"配置目录：{ConfigDirectory}");
            LoggerHelper.Info($"是否使用本地配置目录：{IsUsingLocalConfigDirectory}");
            LoggerHelper.Info($"日志目录：{LogsDirectory}");

            var backupCount = Directory.Exists(DataRoot)
                ? Directory.EnumerateFiles(DataRoot, "*.backupMFA", SearchOption.AllDirectories).Count()
                : 0;
            var tempDirExists = Directory.Exists(TempDirectory);
            LoggerHelper.Info($"备份文件数量：{backupCount}");
            LoggerHelper.Info($"临时目录是否存在：{tempDirExists}");
        }
        catch
        {
            // Avoid breaking startup for diagnostics.
        }
    }

    public static void CleanupObsoleteExecutableBackups(Action<string>? logInfo = null, Action<string>? logWarning = null)
    {
        try
        {
            if (!Directory.Exists(InstallRoot))
                return;

            foreach (var backupFile in Directory.EnumerateFiles(InstallRoot, "*.backupMFA", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    File.SetAttributes(backupFile, FileAttributes.Normal);
                    File.Delete(backupFile);
                    logInfo?.Invoke($"已清理 backupMFA 文件：文件={backupFile}");
                }
                catch (Exception ex)
                {
                    logWarning?.Invoke($"清理 backupMFA 文件失败：文件={backupFile}，原因={ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            logWarning?.Invoke($"处理旧主程序 backupMFA 清理失败：原因={ex.Message}");
        }
    }
}
