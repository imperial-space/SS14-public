using System.IO;
using System.Linq;
using Content.Shared.Imperial.CentCom;
using Content.Shared.Imperial.CentCom.Types;
using Content.Shared.Imperial.ICCVar;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.Server.Imperial.CentCom.Systems;

public sealed partial class CentComTemplateSystem
{
    private static readonly ProtoId<CentComFieldPrototype> StationField = "StationCode";
    private static readonly ProtoId<CentComFieldPrototype> DateField = "Date";
    private static readonly ProtoId<CentComFieldPrototype> OperatorField = "OperatorFullName";
    private static readonly ProtoId<CentComFieldPrototype> CaptainField = "Captain";

    private const string BackupExtension = "bak";

    /// <summary>Содержимое файла; null — ещё не читали.</summary>
    private List<CentComTemplate>? _templates;

    #region API

    /// <summary>Все шаблоны сервера. Пока файла нет — стартовый набор из прототипов.</summary>
    public IReadOnlyList<CentComTemplate> GetTemplates()
    {
        return _templates ??= Read() ?? GetStartTemplates();
    }

    #endregion

    private ResPath GetPath()
    {
        return new ResPath(_cfg.GetCVar(ICCVars.CentComTemplatesFile)).ToRootedPath();
    }

    private List<CentComTemplate>? Read()
    {
        var path = GetPath();
        var backup = path.WithExtension(BackupExtension);
        if (!_resources.UserData.Exists(path))
        {
            // Запись оборвалась на полпути: прежний список остался в копии.
            if (!_resources.UserData.Exists(backup))
                return null;

            _resources.UserData.Rename(backup, path);
        }

        try
        {
            using var reader = _resources.UserData.OpenText(path);
            var stream = new YamlStream();
            stream.Load(reader);
            if (stream.Documents.Count > 0 && stream.Documents[0].RootNode.ToDataNode() is SequenceDataNode root)
                return Serialization.Read<List<CentComTemplate>>(root, notNullableOverride: true);

            Log.Error($"CentCom templates file {path} is not a list.");
        }
        catch (Exception e) // Файл правят и руками: при любой ошибке в нём окно всё равно должно открыться.
        {
            Log.Error($"Failed to read CentCom templates {path}: {e}");
        }

        // Испорченный файл откладываем, чтобы первое же сохранение не стёрло чужую работу.
        try
        {
            _resources.UserData.Rename(path, path.WithExtension($"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}.broken"));
        }
        catch (IOException e)
        {
            Log.Error($"Failed to set aside broken CentCom templates {path}: {e}");
            return null;
        }

        return Read();
    }

    /// <summary>Записать список через временный файл; прежний остаётся рядом копией.</summary>
    private bool TryWrite(List<CentComTemplate> templates)
    {
        var path = GetPath();
        var temp = path.WithExtension("tmp");
        try
        {
            _resources.UserData.CreateDir(path.Directory);
            using (var writer = _resources.UserData.OpenWriteText(temp))
            {
                var node = Serialization.WriteValueAs<SequenceDataNode>(templates);
                new YamlStream(new YamlDocument(node.ToYamlNode())).Save(writer, false);
            }

            if (_resources.UserData.Exists(path))
            {
                var backup = path.WithExtension(BackupExtension);
                if (_resources.UserData.Exists(backup))
                    _resources.UserData.Delete(backup);
                _resources.UserData.Rename(path, backup);
            }

            _resources.UserData.Rename(temp, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Failed to write CentCom templates {path}: {e}");
            return false;
        }

        _templates = templates;
        return true;
    }

    private List<CentComTemplate> GetStartTemplates()
    {
        var station = GetFieldToken(StationField);
        var templates = new List<CentComTemplate>();

        foreach (var proto in Prototypes.EnumeratePrototypes<CentComAnnouncePrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
        {
            templates.Add(new CentComTemplate
            {
                Id = templates.Count + 1,
                Kind = CentComTemplateKind.Announcement,
                Name = Loc.GetString(proto.Desc),
                Section = Loc.GetString(proto.Section),
                Text = Loc.GetString(proto.Message, ("station", station)),
                Color = proto.Color,
            });
        }

        foreach (var proto in Prototypes.EnumeratePrototypes<CentComPaperPrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
        {
            templates.Add(new CentComTemplate
            {
                Id = templates.Count + 1,
                Kind = CentComTemplateKind.Paper,
                Name = Loc.GetString(proto.Name),
                Section = Loc.GetString(proto.Section),
                Text = Loc.GetString(proto.Content,
                    ("station", station),
                    ("date", GetFieldToken(DateField)),
                    ("operator", GetFieldToken(OperatorField)),
                    ("captain", GetFieldToken(CaptainField)),
                    ("decision", GetManualToken(Loc.GetString("centcom-field-decision")))),
                StampState = proto.StampState,
                Color = proto.StampColor,
            });
        }

        return templates;
    }

    private string GetFieldToken(ProtoId<CentComFieldPrototype> field)
    {
        return GetToken(Prototypes.Index(field));
    }
}
