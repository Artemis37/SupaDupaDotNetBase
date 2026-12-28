namespace Payment.Api.Services;

public enum PaymentMode
{
    /// <summary>Charges at once.</summary>
    Approve,

    /// <summary>Refuses the charge.</summary>
    Decline,

    /// <summary>Charges after <c>Payment:SlowSeconds</c>.</summary>
    Slow,

    /// <summary>Charges at once but answers after <c>Payment:HangSeconds</c>, when the caller has given up.</summary>
    ChargeThenHang
}

/// <summary>How the fake provider behaves, for every caller. In memory: a restart goes back to Approve.</summary>
public class PaymentBehavior
{
    public PaymentMode Mode { get; set; } = PaymentMode.Approve;
}
