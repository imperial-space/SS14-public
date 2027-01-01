namespace Content.Shared.Imperial.CentCom.Types;

/// <summary>Откуда берётся значение поля автозаполнения.</summary>
public enum CentComFieldSource : byte
{
    StationCode,
    StationName,
    CrewName,
    Fax,
    Date,
    Time,
    ShiftTime,
    OperatorFullName,
    OperatorName,
    OperatorSurname,
    OperatorPosition,
    OperatorDepartment,
}
