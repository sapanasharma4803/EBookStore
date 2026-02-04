namespace EBookStore.Web.Models.Enum
{
    public enum StatusEnum
    {
        Inactive = 0,
        Active = 1
    }
    public enum CustomerStatus
    {
        Active = 1,
        Inactive = 2,
        Blocked = 3,
        Suspended = 4,
        Deleted = 5
    }
    public enum FormatType
    {
        None =0,
        EbookDownload = 1,   // downloadable file (user gets file)
        EbookReadOnline = 2, // read in-app/webviewer (no direct download)
        Physical = 3         // physical shipped book
    }

    public enum Currency
    {
        INR = 1,
        USD = 2
    }
    public enum PaymentMethod
    {
        None = 0,
        CCAvenue = 1,
        RazorPay = 2
    }

    public enum PaymentStatus
    {
        Pending = 0,           // Order created, payment not yet attempted or pending confirmation
        Processing = 1,        // Payment initiated, waiting for gateway response
        Paid = 2,              // Payment successfully completed

        Failed = 3,            // Payment failed due to gateway/issuer issues
        Cancelled = 4,         // Payment cancelled by user or system before completion

        Refunded = 5,          // Full payment refunded
        PartiallyRefunded = 6, // Partial refund processed

        Chargeback = 7,        // Customer filed a dispute with bank
        OnHold = 8             // Payment put on hold (e.g., risk check, 3-D secure pending)
    }
    public enum ShippingStatus
    {
        Pending = 0,             // Order placed but shipping not started
        Processing = 1,          // Seller/warehouse is preparing the shipment
        Packed = 2,              // Items are packed and ready for dispatch
        Shipped = 3,             // Handed over to courier / in transit
        InTransit = 4,           // Moving between hubs (optional but useful)
        OutForDelivery = 5,      // Delivery agent is out with the package
        Delivered = 6,           // Successfully delivered to customer

        DeliveryFailed = 7,      // Courier couldn’t deliver (address not found, customer unavailable)
        ReturnedToOrigin = 8,    // Product returned back to seller/warehouse
        Cancelled = 9            // Shipment cancelled before shipping.
    }
    public enum CustomerType
    {
        General = 1,
        Student = 2,
        Faculty = 3
    }
    public enum AddressType
    {
        Billing = 1,
        Shipping = 2
    }

    public enum OrderStatus
    {
        Pending,
        Paid,
        Processing,
        Completed,
        Shipped,
        Cancelled,
        Refunded
    }
}
