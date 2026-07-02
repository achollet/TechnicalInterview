using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

namespace Shop.Core;

public class Product
{
    public int Id { get; }
    public string Name { get; }
    public decimal UnitPrice { get; }

    public Product(int id, string name, decimal unitPrice)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Product name is required.", nameof(name));
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price cannot be negative.");

        Id = id;
        Name = name;
        UnitPrice = unitPrice;
    }
}

public class Customer
{
    public int Id { get; }
    public string Name { get; }
    public string? Email { get; }

    public Customer(int id, string name, string? email)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Customer name is required.", nameof(name));

        Id = id;
        Name = name;
        Email = email;
    }
}

public class CartItem
{
    public Product Product { get; }
    public int Quantity { get; internal set; }

    internal CartItem(Product product, int quantity)
    {
        Product = product;
        Quantity = quantity;
    }
}

public class Cart
{
    private readonly List<CartItem> _items = new();

    public int CustomerId { get; }
    public IReadOnlyList<CartItem> Items => _items;

    public Cart(int customerId)
    {
        CustomerId = customerId;
    }

    public void AddItem(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        var existing = _items.FirstOrDefault(i => i.Product.Id == product.Id);
        if (existing is null)
        {
            _items.Add(new CartItem(product, quantity));
        }
        else
        {
            existing.Quantity += quantity;
        }
    }

    public void RemoveItem(int productId)
    {
        _items.RemoveAll(i => i.Product.Id == productId);
    }

    // [REVIEW][S2 - #9] Aucune validation de l'entrée : une quantité négative ou nulle est acceptée,
    // contrairement à AddItem juste au-dessus. Une quantité négative produit un total négatif au checkout
    // (le client se fait "rembourser"). Relance : quelle est la convention pour quantity = 0 ? (supprimer la ligne ?)
    public void UpdateQuantity(int productId, int quantity)
    {
        var item = _items.FirstOrDefault(i => i.Product.Id == productId);
        if (item != null)
        {
            item.Quantity = quantity;
        }
    }
}

public class CartService
{
    public Cart CreateCart(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return new Cart(customer.Id);
    }

    public decimal GetTotal(Cart cart)
    {
        ArgumentNullException.ThrowIfNull(cart);
        return cart.Items.Sum(i => i.Product.UnitPrice * i.Quantity);
    }
}

public class InventoryService
{
    private readonly ConcurrentDictionary<int, int> _stockByProductId = new();
    private readonly Dictionary<int, int> _reservedByProductId = new();

    public void SetStock(int productId, int quantity)
    {
        if (quantity < 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Stock cannot be negative.");

        _stockByProductId[productId] = quantity;
    }

    public Task<int> GetStockAsync(int productId)
    {
        _stockByProductId.TryGetValue(productId, out var stock);
        return Task.FromResult(stock);
    }

    public bool TryTakeStock(int productId, int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        while (true)
        {
            if (!_stockByProductId.TryGetValue(productId, out var current) || current < quantity)
                return false;

            if (_stockByProductId.TryUpdate(productId, current - quantity, current))
                return true;
        }
    }

    // [REVIEW][S3 - #13] Race condition check-then-act : entre la lecture (stock - reserved) et l'écriture,
    // un autre thread peut réserver le même stock => survente. De plus _reservedByProductId est un Dictionary
    // non thread-safe (corruption possible) alors que le champ _stockByProductId est un ConcurrentDictionary —
    // l'incohérence devrait alerter. Relance : comment corriger ? (lock, ConcurrentDictionary + AddOrUpdate ne suffit
    // pas seul car la décision dépend de deux sources — il faut un verrou ou une structure de réservation atomique).
    // [REVIEW][S2 - #8] .Result sur GetStockAsync : sync-over-async, risque de deadlock selon le contexte
    // et signature mensongère. Relance : pourquoi est-ce dangereux ? Que proposer ? (async jusqu'au bout)
    public bool ReserveStock(int productId, int quantity)
    {
        var stock = GetStockAsync(productId).Result;
        _reservedByProductId.TryGetValue(productId, out var reserved);

        if (stock - reserved >= quantity)
        {
            if (_reservedByProductId.ContainsKey(productId))
            {
                _reservedByProductId[productId] = _reservedByProductId[productId] + quantity;
            }
            else
            {
                _reservedByProductId.Add(productId, quantity);
            }

            return true;
        }

        return false;
    }
}

public enum DiscountType
{
    Percentage,
    FixedAmount
}

public class Discount
{
    public string Code { get; set; } = "";
    public DiscountType Type { get; set; }
    // [REVIEW][S2 - #7] double pour des montants d'argent : erreurs de représentation binaire (0.1 + 0.2 != 0.3).
    // Tout le reste de la lib utilise decimal (Product.UnitPrice). Relance : pourquoi decimal pour l'argent ?
    public double Value { get; set; }
    public double MinimumTotal { get; set; }
    // [REVIEW][S2 - #11] Date d'expiration comparée à DateTime.Now plus bas : heure locale (bug au changement
    // d'heure / serveurs multi-fuseaux) et non testable. Relance : UtcNow ? TimeProvider / horloge injectée ?
    public DateTime ExpiresAt { get; set; }
}

public class DiscountEngine
{
    // [REVIEW][S2 - #10] Exposition d'état mutable : n'importe quel appelant peut faire
    // ActiveDiscounts.Clear() ou ajouter une remise sans passer par RegisterDiscount.
    // Relance : IReadOnlyList + champ privé ? Quel est le risque concret ?
    public List<Discount> ActiveDiscounts { get; } = new();

    public void RegisterDiscount(Discount discount)
    {
        ActiveDiscounts.Add(discount);
    }

    public Discount? ValidateCode(string code)
    {
        try
        {
            Discount? found = null;
            // [REVIEW][S1 - #6] La boucle continue de parcourir toute la liste alors que le résultat est déjà
            // trouvé : pas de break / return immédiat, la condition de sortie n'est évaluée qu'après la boucle.
            // Relance : et si deux remises ont le même code ? (ici la DERNIÈRE gagne — comportement implicite)
            for (var i = 0; i < ActiveDiscounts.Count; i++)
            {
                if (ActiveDiscounts[i].Code.ToUpper() == code.ToUpper())
                {
                    if (ActiveDiscounts[i].ExpiresAt > DateTime.Now)
                    {
                        found = ActiveDiscounts[i];
                    }
                }
            }

            if (found == null)
            {
                // [REVIEW][S1 - #3bis] Exception utilisée comme contrôle de flux (on la jette pour la rattraper
                // trois lignes plus bas) + type Exception générique au lieu d'un type dédié.
                throw new Exception("Invalid discount code: " + code);
            }

            return found;
        }
        // [REVIEW][S1 - #3] catch (Exception) qui avale TOUT : un code null (NullReferenceException sur
        // code.ToUpper()) est silencieusement transformé en "code invalide", et un vrai bug serait masqué.
        // Relance : quelle est la différence entre "code inconnu" (cas métier) et une exception (cas anormal) ?
        catch (Exception)
        {
            return null;
        }
    }

    // [REVIEW][S1 - #5] Pyramide de 6 niveaux d'imbrication : les gardes (cart null, codes null) devraient
    // être des early returns en tête de méthode, et le corps extrait en petites méthodes.
    // Relance : réécrivez mentalement la méthode avec des guard clauses — combien de niveaux restent ?
    // [REVIEW][S1 - #5bis] Incohérence : ici discount.Code == code est SENSIBLE à la casse alors que
    // ValidateCode compare en ToUpper() => "summer15" passe la validation mais donne 0 de remise.
    public double CalculateBestDiscount(Cart cart, IEnumerable<string> codes)
    {
        double best = 0;
        if (cart != null)
        {
            if (codes != null)
            {
                foreach (var code in codes)
                {
                    foreach (var discount in ActiveDiscounts)
                    {
                        if (discount.Code == code)
                        {
                            if (discount.ExpiresAt > DateTime.Now)
                            {
                                // [REVIEW][S2 - #12] Le total du panier est recalculé À CHAQUE itération
                                // code × discount (O(n²) inutile) alors qu'il est invariant : à calculer une
                                // seule fois avant les boucles — ou mieux, réutiliser CartService.GetTotal.
                                // [REVIEW][S1 - #2] Nommage : "tmp" ne dit rien ("cartTotal").
                                // [REVIEW][S1 - #4] Duplication : ce calcul de total existe déjà dans
                                // CartService.GetTotal (et une 3e fois dans CheckoutService.Checkout).
                                double tmp = 0;
                                foreach (var item in cart.Items)
                                {
                                    tmp = tmp + (double)item.Product.UnitPrice * item.Quantity;
                                }

                                if (tmp >= discount.MinimumTotal)
                                {
                                    double amount;
                                    if (discount.Type == DiscountType.Percentage)
                                    {
                                        amount = tmp * discount.Value / 100;
                                    }
                                    else
                                    {
                                        amount = discount.Value;
                                    }

                                    if (amount > best)
                                    {
                                        best = amount;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // [REVIEW][S3 - #7bis] Troncature au lieu d'arrondi : 2.9985 devient 2.99 au lieu de 3.00.
        // Combiné au double, le client est systématiquement lésé (ou avantagé) d'un centime.
        // Relance : quelle règle d'arrondi pour de l'argent ? (Math.Round + MidpointRounding explicite, en decimal)
        return Math.Truncate(best * 100) / 100;
    }
}

public class Order
{
    public Guid Id { get; } = Guid.NewGuid();
    public int CustomerId { get; set; }
    public string CustomerEmail { get; set; } = "";
    public List<CartItem> Lines { get; } = new();
    // [REVIEW][S2 - #7] Encore double pour de l'argent (Total, ShippingCost) alors que le domaine est en decimal.
    public double Total { get; set; }
    public double ShippingCost { get; set; }
    // [REVIEW][S3 - #14] Un booléen IsPaid mutable et public tient lieu de machine à états : rien n'empêche
    // de repayer une commande payée, ni d'annuler/expédier. Relance : quels états a une commande ?
    // Comment empêcher les transitions invalides ? (enum + méthodes de transition, setters privés)
    public bool IsPaid { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // [REVIEW][S3 - #14] Non idempotent : appeler ApplyDiscount deux fois avec le même code cumule la remise.
    // Aucune trace de QUELLE remise a été appliquée. Total peut devenir négatif (amount > Total).
    public void ApplyDiscount(double amount)
    {
        Total = Total - amount;
    }
}

public class CheckoutService
{
    private readonly InventoryService _inventory;
    private readonly DiscountEngine _discounts;

    public CheckoutService(InventoryService inventory, DiscountEngine discounts)
    {
        _inventory = inventory;
        _discounts = discounts;
    }

    public Order Checkout(Cart cart, Customer customer, string? discountCode)
    {
        // [REVIEW][S1 - #1] NullReferenceException : Customer.Email est déclaré string? (nullable) —
        // le compilateur émet d'ailleurs le warning CS8602 ici. Un client sans email fait planter le checkout.
        // Relance : où gérer ce cas ? (validation en entrée + que signifie "pas d'email" pour une commande ?)
        var email = customer.Email.ToUpper();

        foreach (var item in cart.Items)
        {
            // [REVIEW][S2 - #8] Sync-over-async (.Result) — cf. ReserveStock. En plus, ReserveStock refait
            // lui-même ce GetStockAsync : double lecture du stock, et la valeur peut avoir changé entre les deux.
            var stock = _inventory.GetStockAsync(item.Product.Id).Result;
            if (stock < item.Quantity)
            {
                throw new Exception("Not enough stock for " + item.Product.Name);
            }

            // [REVIEW][S3 - #13bis] La valeur de retour de ReserveStock (bool) est IGNORÉE : si la réservation
            // échoue, le checkout continue quand même. Et si un item au milieu du panier échoue, les réservations
            // déjà faites ne sont jamais libérées (pas de compensation/rollback).
            _inventory.ReserveStock(item.Product.Id, item.Quantity);
        }

        // [REVIEW][S1 - #4] 3e duplication du calcul de total (CartService.GetTotal existe) + "tmp" + double.
        double tmp = 0;
        foreach (var item in cart.Items)
        {
            tmp = tmp + (double)item.Product.UnitPrice * item.Quantity;
        }

        var order = new Order
        {
            CustomerId = cart.CustomerId,
            CustomerEmail = email,
            Total = tmp
        };
        order.Lines.AddRange(cart.Items);

        if (discountCode != null)
        {
            var discount = _discounts.ValidateCode(discountCode);
            if (discount != null)
            {
                var amount = _discounts.CalculateBestDiscount(cart, new[] { discountCode });
                order.ApplyDiscount(amount);
            }
        }

        // [REVIEW][S1 - #2] Magic numbers : 100 (seuil de livraison gratuite) et 5.9 (frais de port) en dur,
        // sans nom ni configuration. Relance : où mettre ces règles ? (constantes nommées a minima, config/politique idéalement)
        // [REVIEW][S2 - #2bis] Le seuil est comparé au total AVANT remise (tmp) : un panier à 110 € avec 20 €
        // de remise garde la livraison gratuite — est-ce la règle métier voulue ? Personne ne l'a spécifié.
        if (tmp > 100)
        {
            order.ShippingCost = 0;
        }
        else
        {
            order.ShippingCost = 5.9;
        }

        // [REVIEW][S1 - #6bis] Garde évaluée bien trop tard : le panier vide est détecté APRÈS avoir
        // réservé du stock et calculé les totaux (et les réservations ne sont pas annulées).
        // Les validations (cart vide, customer null...) doivent ouvrir la méthode.
        if (cart.Items.Count == 0)
        {
            throw new Exception("Cart is empty");
        }

        return order;
    }

    // [REVIEW][S3 - #14bis] Non idempotent : chaque appel de Pay additionne ShippingCost au Total.
    // Payer deux fois = facturer deux fois les frais de port. Aucun garde sur IsPaid déjà à true.
    // Relance : que doit faire un 2e appel ? (no-op ? exception ? — discussion idempotence des paiements)
    public void Pay(Order order)
    {
        order.Total = order.Total + order.ShippingCost;
        order.IsPaid = true;
    }
}

public static class OrderHelper
{
    public static string Process(Order order)
    {
        var result = "";
        result = result + "Order " + order.Id + " for customer " + order.CustomerId + "\n";
        foreach (var line in order.Lines)
        {
            result = result + line.Product.Name + " x" + line.Quantity + " = "
                   + (double)line.Product.UnitPrice * line.Quantity + "\n";
        }

        result = result + "Shipping: " + order.ShippingCost + "\n";
        result = result + "Total: " + order.Total;
        return result;
    }
}

public class ShopDbContext : DbContext
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().Ignore(o => o.Lines);
    }
}
