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
