using Shop.Core;

namespace Shop.Core.Tests;

public class CartTests
{
    private static Product Keyboard() => new(1, "Keyboard", 49.90m);
    private static Product Mouse() => new(2, "Mouse", 19.99m);

    [Fact]
    public void AddItem_NewProduct_AddsLine()
    {
        var cart = new Cart(customerId: 1);

        cart.AddItem(Keyboard(), 2);

        var item = Assert.Single(cart.Items);
        Assert.Equal(1, item.Product.Id);
        Assert.Equal(2, item.Quantity);
    }

    [Fact]
    public void AddItem_ExistingProduct_MergesQuantity()
    {
        var cart = new Cart(customerId: 1);
        var keyboard = Keyboard();

        cart.AddItem(keyboard, 1);
        cart.AddItem(keyboard, 2);

        var item = Assert.Single(cart.Items);
        Assert.Equal(3, item.Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_NonPositiveQuantity_Throws(int quantity)
    {
        var cart = new Cart(customerId: 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => cart.AddItem(Keyboard(), quantity));
    }

    [Fact]
    public void GetTotal_MultipleLines_SumsLineTotals()
    {
        var cart = new Cart(customerId: 1);
        cart.AddItem(Keyboard(), 1);
        cart.AddItem(Mouse(), 3);

        var total = new CartService().GetTotal(cart);

        Assert.Equal(109.87m, total);
    }
}

public class InventoryServiceTests
{
    [Fact]
    public async Task GetStockAsync_UnknownProduct_ReturnsZero()
    {
        var inventory = new InventoryService();

        Assert.Equal(0, await inventory.GetStockAsync(42));
    }

    [Fact]
    public async Task TryTakeStock_EnoughStock_DecrementsAndReturnsTrue()
    {
        var inventory = new InventoryService();
        inventory.SetStock(1, 5);

        Assert.True(inventory.TryTakeStock(1, 3));
        Assert.Equal(2, await inventory.GetStockAsync(1));
    }

    [Fact]
    public async Task TryTakeStock_NotEnoughStock_ReturnsFalseAndKeepsStock()
    {
        var inventory = new InventoryService();
        inventory.SetStock(1, 2);

        Assert.False(inventory.TryTakeStock(1, 3));
        Assert.Equal(2, await inventory.GetStockAsync(1));
    }
}

public class DiscountEngineTests
{
    [Fact]
    public void CalculateBestDiscount_PercentageCode_ReturnsDiscountAmount()
    {
        var engine = new DiscountEngine();
        engine.RegisterDiscount(new Discount
        {
            Code = "SUMMER15",
            Type = DiscountType.Percentage,
            Value = 15,
            ExpiresAt = DateTime.Now.AddDays(1)
        });
        var cart = new Cart(customerId: 1);
        cart.AddItem(new Product(1, "Headset", 19.99m), 1);

        var amount = engine.CalculateBestDiscount(cart, new[] { "SUMMER15" });

        // [REVIEW][S3 - #15] LE TEST VALIDE LE BUG : 15 % de 19,99 = 2,9985, qui doit s'arrondir à 3,00.
        // Le test verrouille la valeur tronquée 2,99 — un test vert n'est pas une preuve de correction.
        // Le meilleur signal du candidat : questionner la valeur attendue au lieu de faire confiance au test.
        Assert.Equal(2.99, amount);
    }

    [Fact]
    public void ValidateCode_KnownCode_ReturnsDiscount()
    {
        var engine = new DiscountEngine();
        engine.RegisterDiscount(new Discount { Code = "WELCOME", ExpiresAt = DateTime.Now.AddDays(1) });

        var discount = engine.ValidateCode("welcome");

        Assert.NotNull(discount);
    }

    [Fact]
    public void ValidateCode_UnknownCode_ReturnsNull()
    {
        var engine = new DiscountEngine();

        Assert.Null(engine.ValidateCode("NOPE"));
    }
}

public class CheckoutServiceTests
{
    [Fact]
    public void Checkout_WithStock_CreatesOrderWithShipping()
    {
        var inventory = new InventoryService();
        inventory.SetStock(1, 10);
        var checkout = new CheckoutService(inventory, new DiscountEngine());
        var customer = new Customer(1, "John", "john@shop.test");
        var cart = new Cart(customerId: 1);
        cart.AddItem(new Product(1, "Keyboard", 49.90m), 1);

        var order = checkout.Checkout(cart, customer, null);

        Assert.Equal(49.90, order.Total);
        Assert.Equal(5.9, order.ShippingCost);
        Assert.False(order.IsPaid);
    }

    [Fact]
    public void Pay_SetsOrderAsPaid()
    {
        var order = new Order { Total = 50 };

        new CheckoutService(new InventoryService(), new DiscountEngine()).Pay(order);

        Assert.True(order.IsPaid);
    }

    [Fact]
    public void ReserveStock_EnoughStock_ReturnsTrue()
    {
        var inventory = new InventoryService();
        inventory.SetStock(1, 5);

        Assert.True(inventory.ReserveStock(1, 3));
        Assert.False(inventory.ReserveStock(1, 3));
    }
}

public class OrderHelperTests
{
    [Fact]
    public void Process_BuildsOrderSummary()
    {
        var inventory = new InventoryService();
        inventory.SetStock(1, 10);
        var checkout = new CheckoutService(inventory, new DiscountEngine());
        var cart = new Cart(customerId: 1);
        cart.AddItem(new Product(1, "Keyboard", 49.90m), 2);
        var order = checkout.Checkout(cart, new Customer(1, "John", "john@shop.test"), null);

        var summary = OrderHelper.Process(order);

        Assert.Contains("Keyboard x2", summary);
        Assert.Contains("Shipping:", summary);
    }
}
