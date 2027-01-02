using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.Types;

/// <summary>Шаблон оповещения или документа ЦК. Хранится в файле сервера, правится администраторами из игры.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class CentComTemplate
{
    /// <summary>Номер в списке; 0 — шаблон ещё не сохранён.</summary>
    [DataField]
    public int Id;

    /// <summary>Растёт при каждом сохранении: по нему видно, что шаблон успел изменить другой администратор.</summary>
    [DataField]
    public int Revision;

    [DataField]
    public CentComTemplateKind Kind;

    [DataField]
    public string Name = string.Empty;

    /// <summary>Под этим заголовком шаблон стоит в списке; пусто — без раздела.</summary>
    [DataField]
    public string Section = string.Empty;

    /// <summary>Текст с полями автозаполнения в фигурных скобках.</summary>
    [DataField]
    public string Text = string.Empty;

    /// <summary>Отправитель оповещения или подпись печати; пусто — как обычно у ЦК.</summary>
    [DataField]
    public string Sender = string.Empty;

    /// <summary>Цвет оповещения или подписи печати.</summary>
    [DataField]
    public Color Color = Color.Gold;

    /// <summary>Состояние спрайта печати; пусто — без печати.</summary>
    [DataField]
    public string StampState = string.Empty;

    /// <summary>Запретить правку документа на станции.</summary>
    [DataField]
    public bool Locked;

    /// <summary>Кто последним сохранил шаблон.</summary>
    [DataField]
    public string EditedBy = string.Empty;
}
