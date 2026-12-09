namespace Content.Server.Imperial.CentCom.Systems;

public enum CentComSendPaperResult : byte
{
    Success,
    FaxNotFound,
    MultipleFaxesFound,
    NoStation,
    DecisionRequired,
}
