# Guide interviewer — corrigé de la PR `feature/1042-discount-engine-and-checkout`

> **Ne jamais montrer cette branche au candidat.** La PR à reviewer est le diff `main...feature/1042-discount-engine-and-checkout`.
> Chaque défaut est aussi annoté dans le code par un commentaire `// [REVIEW][Sx - #n]` sur cette branche.

## Barème indicatif

- **S1 (junior)** : doit être vu par tout candidat. En rater plusieurs est un signal négatif fort.
- **S2 (intermédiaire)** : attendu d'un profil confirmé.
- **S3 (senior)** : ce qui départage (#13, #14, #15, #20). Un senior doit en voir au moins 2.

Un bon candidat ne fait pas que lister : il **priorise** (bug de prod vs style), **propose un correctif** et **pose des questions métier** (règle d'arrondi ? livraison gratuite avant ou après remise ?).

## Défauts plantés

| # | Sév. | Localisation (`Shop.cs` sauf mention) | Défaut | Question de relance |
|---|------|----------------------------------------|--------|---------------------|
| 1 | S1 | `CheckoutService.Checkout` | `customer.Email.ToUpper()` sur un `string?` → NullReference (warning CS8602 visible au build) | Où gérer un client sans email ? |
| 2 | S1 | `CheckoutService.Checkout` | Magic numbers `100` et `5.9` (livraison) ; bonus : seuil comparé au total **avant** remise | Où vivent ces règles métier ? |
| 3 | S1 | `DiscountEngine.ValidateCode` | `catch (Exception) { return null; }` avale tout + exception comme contrôle de flux | Différence cas métier / cas anormal ? |
| 4 | S1 | `DiscountEngine`, `CheckoutService` | Calcul du total dupliqué 3× alors que `CartService.GetTotal` existe | Comment factoriser ? |
| 5 | S1 | `DiscountEngine.CalculateBestDiscount` | Pyramide de 6 niveaux `if`/`for` au lieu de guard clauses ; bonus : comparaison de code sensible à la casse, incohérente avec `ValidateCode` | Réécrivez avec early returns |
| 6 | S1 | `ValidateCode` (pas de `break`), `Checkout` (garde panier vide en fin) | Conditions de sortie évaluées trop tard | Deux codes identiques : lequel gagne ? |
| 7 | S2 | `Discount`, `Order`, moteur entier | `double` pour l'argent (le reste du domaine est en `decimal`) + troncature au lieu d'arrondi (S3) | Pourquoi `decimal` ? Quelle règle d'arrondi ? |
| 8 | S2 | `InventoryService.ReserveStock`, `Checkout` | `.Result` sur `GetStockAsync` : sync-over-async, deadlock potentiel | Que propager ? (`async` de bout en bout) |
| 9 | S2 | `Cart.UpdateQuantity` | Aucune validation : quantité négative acceptée → total négatif | Convention pour `quantity = 0` ? |
| 10 | S2 | `DiscountEngine.ActiveDiscounts` | `List<>` mutable exposée publiquement | Risque concret ? `IReadOnlyList` ? |
| 11 | S2 | `Discount.ExpiresAt` / comparaisons | `DateTime.Now` : heure locale, non testable | `UtcNow` ? `TimeProvider` injecté ? |
| 12 | S2 | `CalculateBestDiscount` | Total du panier recalculé à chaque itération code×discount (O(n²) inutile) | Qu'est-ce qui est invariant dans la boucle ? |
| 13 | S3 | `InventoryService.ReserveStock` | Race condition check-then-act + `Dictionary` non thread-safe (incohérent avec le `ConcurrentDictionary` voisin) ; bonus : retour `bool` ignoré dans `Checkout`, pas de rollback des réservations | Comment rendre la réservation atomique ? |
| 14 | S3 | `Order.ApplyDiscount`, `CheckoutService.Pay` | Non-idempotence : remise cumulable, `Pay` ajoute les frais de port à chaque appel ; pas de machine à états (`IsPaid` booléen mutable) | Quels états pour une commande ? Que fait un 2e `Pay` ? |
| 15 | S3 | `ShopTests.cs`, `CalculateBestDiscount_PercentageCode_ReturnsDiscountAmount` | **Le test valide le bug** : asserte 2.99 (troncature) au lieu de 3.00 | « Les tests passent » — est-ce suffisant ? |
| 16 | S2 | `CalculateBestDiscount` | `if/else` sur `DiscountType` : chaque nouveau type de remise modifiera la méthode (ouvert/fermé) | Pattern **Strategy** ? (ou switch exhaustif / méthode sur `Discount`) |
| 17 | S1 | `DiscountEngine.ValidateCode` | Nom trompeur : « Validate » qui cherche et retourne une `Discount` | Renommage : `FindActiveDiscount` ? Que dit la signature seule ? |
| 18 | S1/S2 | `OrderHelper.Process` | `Helper`/`Process` : noms vides ; classe statique non substituable ; concaténation de strings en boucle ; formatage des montants dépendant de la culture serveur | Proposez un nom (`ReceiptFormatter.Format`) ; StringBuilder ; quelle culture pour de l'argent ? |
| 19 | S2 | `CheckoutService.Checkout` | Méthode fourre-tout ~50 lignes (SRP) : stock, prix, remise, livraison, validation inline | Extract method + `ShippingPolicy` ; comment tester les frais de port isolément ? |
| 20 | S3 | `Migrations/20260702093000_…​.cs` | **Migration EF qui lock la base au déploiement** : `AlterColumn` int→bigint = réécriture de table sous verrou de schéma ; `UPDATE` sans WHERE ni batching = escalade de verrou + log ; index créé OFFLINE ; `nvarchar(max)` pour un code ; `Down` irréversible (casse des emails perdue) ; dérive modèle/migration (`DiscountCode` absent d'`Order`) | Que se passe-t-il en prod sur 50M de lignes ? Comment déployer sans downtime ? Qu'est-ce qui lock vraiment ? (le `AddColumn` avec default constant est metadata-only) |

## Refactos & design patterns attendus (synthèse)

Au-delà des bugs, on attend des **propositions** de la part des profils confirmés/seniors :

- **Guard clauses / early return** : aplatir la pyramide de `CalculateBestDiscount` (#5), remonter les validations en tête de `Checkout` (#6bis).
- **Extract method / SRP** : découper `Checkout` (#19), factoriser le calcul de total sur `CartService.GetTotal` (#4).
- **Renommages** : `ValidateCode` → `FindActiveDiscount` (#17), `OrderHelper.Process` → `ReceiptFormatter.Format` (#18), `tmp` → `cartTotal` (#2).
- **Strategy** : un calcul par type de remise au lieu du `if/else` sur `DiscountType` (#16).
- **State / machine à états** : `OrderStatus` (enum + transitions) au lieu du booléen `IsPaid` mutable (#14).
- **Policy / value object** : `ShippingPolicy` pour la règle de livraison gratuite (#2, #19) ; type `Money` en `decimal` pour bannir `double` (#7).
- **Encapsulation** : `IReadOnlyList` au lieu de la `List` exposée (#10) ; horloge injectée (`TimeProvider`) au lieu de `DateTime.Now` (#11).

Aucun candidat ne citera tout — ce qui compte : nomme-t-il le problème, et sa proposition est-elle proportionnée ?

## Conduite des 30 minutes (suggestion)

1. **0–5 min** : contexte, le candidat lit le diff en silence ou en pensant à voix haute.
2. **5–20 min** : tour libre — noter ce qu'il repère spontanément et dans quel ordre (les S3 d'abord = très bon signe).
3. **20–28 min** : relances ciblées sur ce qu'il n'a pas vu (commencer par les S1 manquants, puis un S3 : `ReserveStock`, la migration EF ou le test-piège).
4. **28–30 min** : lui demander de prioriser : « vous ne pouvez demander que 3 changements avant merge, lesquels ? » (attendu : #20/#13/#14 ou #7 avant le style).

## Hors périmètre (à ne pas compter contre le candidat)

- Le fichier unique multi-classes : choix assumé du support pour faciliter la lecture du diff. Si le candidat le mentionne, c'est un plus — répondre « choix du support, hors périmètre ».
- L'absence de DI/interfaces sur `InventoryService`/`DiscountEngine` : discussion bonus acceptable, pas un défaut planté.
