using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Shop.Core.Migrations;

// [REVIEW][S3 - #20] Cette migration peut verrouiller la table Orders (la plus grosse de la base) pendant
// tout le déploiement. Détail des opérations ci-dessous. Relance globale : que se passe-t-il en prod pendant
// que cette migration tourne sur une table de 50M de lignes ? Comment la découper/déployer sans downtime ?
[DbContext(typeof(ShopDbContext))]
[Migration("20260702093000_AddDiscountTrackingToOrders")]
public partial class AddDiscountTrackingToOrders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // [REVIEW][S2 - #20a] nvarchar(max) pour un code promo (~20 chars) : taille non bornée, stockage
        // hors-ligne possible, et surtout colonne NON indexable. NOT NULL + default constant est OK
        // (metadata-only sur SQL Server moderne) — le candidat qui sait distinguer ce qui lock de ce qui
        // ne lock pas marque des points.
        migrationBuilder.AddColumn<string>(
            name: "DiscountCode",
            table: "Orders",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "");

        // [REVIEW][S3 - #20b] LE VRAI DANGER : changer le type int -> bigint réécrit TOUTE la table sous
        // verrou de schéma (Sch-M) — toutes les lectures/écritures sur Orders sont bloquées pendant des
        // minutes/heures selon la volumétrie. À faire en plusieurs étapes (nouvelle colonne + backfill par
        // lots + bascule), pas dans une migration de déploiement.
        migrationBuilder.AlterColumn<long>(
            name: "CustomerId",
            table: "Orders",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "int");

        // [REVIEW][S3 - #20c] UPDATE sans WHERE ni batching : une seule transaction sur toutes les lignes ->
        // escalade de verrou au niveau table + explosion du journal de transactions. Et pourquoi un UPPER
        // de TOUS les emails dans une migration "discount" ? (changement de données caché dans un changement
        // de schéma — à séparer et à batcher : UPDATE TOP (n) ... en boucle).
        migrationBuilder.Sql("UPDATE Orders SET CustomerEmail = UPPER(CustomerEmail)");

        // [REVIEW][S3 - #20d] Création d'index OFFLINE (défaut EF) : bloque les écritures sur Orders pendant
        // toute la construction. Sur SQL Server Enterprise : ONLINE = ON. Sinon : fenêtre de maintenance.
        migrationBuilder.CreateIndex(
            name: "IX_Orders_CustomerEmail",
            table: "Orders",
            column: "CustomerEmail");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_CustomerEmail",
            table: "Orders");

        migrationBuilder.DropColumn(
            name: "DiscountCode",
            table: "Orders");
        // [REVIEW][S2 - #20e] Down incomplet : CustomerId reste en bigint et les emails restent en UPPER
        // (perte de données irréversible — la casse d'origine est perdue). Le rollback est impossible.
    }
}
