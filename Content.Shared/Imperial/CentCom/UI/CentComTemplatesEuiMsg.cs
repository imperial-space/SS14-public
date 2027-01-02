using Content.Shared.Eui;
using Content.Shared.Imperial.CentCom.Types;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.UI;

public static class CentComTemplatesEuiMsg
{
    /// <summary>Клиент просит свежие станции, факсы и значения полей.</summary>
    [Serializable, NetSerializable]
    public sealed class RequestTargets : EuiMessageBase
    {
    }

    /// <summary>Ответ сервера: станции со значениями полей и факсы.</summary>
    [Serializable, NetSerializable]
    public sealed class Targets : EuiMessageBase
    {
        public List<CentComStationEntry> Stations = new();
        public List<CentComFaxEntry> Faxes = new();
    }

    [Serializable, NetSerializable]
    public sealed class Save : EuiMessageBase
    {
        public CentComTemplate Template = new();
    }

    /// <summary>Ответ сервера: шаблон сохранён под этим номером.</summary>
    [Serializable, NetSerializable]
    public sealed class Saved : EuiMessageBase
    {
        public int Id;
    }

    [Serializable, NetSerializable]
    public sealed class Delete : EuiMessageBase
    {
        public int Id;
    }

    /// <summary>Отправить текст на станцию. Шаблон передаётся целиком: его могли поправить на один раз.</summary>
    [Serializable, NetSerializable]
    public sealed class Send : EuiMessageBase
    {
        public CentComTemplate Template = new();
        public NetEntity? Station;
        public NetEntity? Fax;

        /// <summary>То, что вписал администратор: данные оператора и ручные поля.</summary>
        public Dictionary<string, string> Values = new();
    }

    /// <summary>Ответ сервера: строка состояния внизу окна.</summary>
    [Serializable, NetSerializable]
    public sealed class Status : EuiMessageBase
    {
        public string Text = string.Empty;
        public bool Error;
    }
}
