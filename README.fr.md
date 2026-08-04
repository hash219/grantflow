# GrantFlow

**Une implémentation de référence d'une solution moderne de gestion des subventions sur Microsoft Power Platform, Dynamics 365, Dataverse et Azure — construite comme une équipe de livraison devrait avoir le mandat de le faire.**

[English](README.md) · [Français](README.fr.md)

---

## Ce que c'est (et ce que ce n'est pas)

Il s'agit d'une **implémentation de référence à but de portfolio**. Ce n'est pas un système en production et ce dépôt n'est affilié à aucun organisme fédéral. Il existe pour répondre concrètement, plutôt qu'en prose, à une seule question :

> *Quand un gestionnaire du développement affirme qu'il « établira des pratiques exemplaires, des normes de codage, des stratégies de branches et des pipelines DevOps », à quoi cela ressemble-t-il réellement dans un dépôt ?*

Tout ici se compile et tous les tests s'exécutent. Aucun pseudocode, aucun `TODO : à implémenter`, aucune capture d'écran tenant lieu de code.

| | |
|---|---|
| **Domaine** | Subventions et contributions à la recherche — concours, demandes, admissibilité, évaluation par les pairs, classement au mérite, octrois, paiements |
| **Plateforme** | Dataverse, applications pilotées par modèle, Power Pages, Power Automate, Azure Functions, Azure Service Bus, Application Insights |
| **Langages** | C# (.NET Standard 2.0 / .NET Framework 4.6.2 / .NET 8), TypeScript |
| **Tests** | 3 589 tests C# et 53 tests TypeScript, sans cadre de simulation, exécutés en moins d'une seconde |
| **Bilinguisme** | Modèle de données, interface, portail, messages de validation et documentation en français et en anglais |
| **Accessibilité** | WCAG 2.1 AA comme barrière de compilation, et non comme commentaire de révision |

---

## L'idée d'architecture qui mérite d'être reprise

La plupart du code de plugiciel Dynamics 365 est intestable, et le milieu s'est discrètement entendu pour considérer cela comme normal. Les règles d'affaires sont soudées à `IOrganizationService` : la seule façon de les exercer est de déployer puis de cliquer. Les équipes compensent avec des scénarios de régression manuels, et la vélocité s'effondre autour du neuvième sprint.

GrantFlow inverse la dépendance :

```
┌──────────────────────────────────────────────────────────────┐
│  GrantFlow.Domain            netstandard2.0                  │
│  Règles d'affaires pures. Aucune référence à Dataverse.      │
│  Admissibilité · Conflits d'intérêts · Normalisation         │
│  Classement · Calendriers de paiement par exercice           │
│                                                              │
│  ✔ 3 589 tests, sans simulacres, en quelques millisecondes   │
└───────────────▲──────────────────▲───────────────▲───────────┘
                │                  │               │
    ┌───────────┴──────┐  ┌────────┴───────┐  ┌────┴──────────┐
    │ GrantFlow        │  │ GrantFlow      │  │ merit-score-  │
    │ .Plugins         │  │ .Integrations  │  │ matrix (PCF)  │
    │ net462           │  │ .NET 8         │  │ TypeScript    │
    │ Adaptateurs      │  │ ORCID, NE,     │  │ Grille        │
    │ minces.          │  │ ISO 20022      │  │ d'évaluation  │
    └──────────────────┘  └────────────────┘  └───────────────┘
```

Le moteur qui décide *ce qui est admissible* n'a jamais entendu parler de Dataverse. Il peut être testé de façon exhaustive, relu par un analyste de politiques, et réutilisé tel quel par une fonction Azure, une API de portail ou un traitement par lots.

**Conséquence pour un gestionnaire de la livraison :** la surface coûteuse à tester se réduit à quelques adaptateurs minces, et la partie qui change à chaque sprint — la politique — devient la moins chère à vérifier.

→ [ADR-0002 : Plugiciels minces, domaine pur](docs/adr/0002-thin-plugins-pure-domain.md)

---

## Trois problèmes traités sérieusement

### 1. Détection des conflits d'intérêts

L'attribution des évaluateurs est un problème de graphe aux conséquences juridiques. GrantFlow modélise le réseau de relations entre les évaluateurs et les personnes nommées dans une demande, puis applique douze règles, chacune classée comme **absolue** (l'évaluateur doit être retiré) ou **gérable** (déclarer et consigner).

Le résultat n'est jamais un booléen : c'est une liste vérifiable de constatations, chacune avec un code, une gravité, une justification bilingue et la preuve qui l'a déclenchée — parce que « le système a dit non » n'est pas une réponse défendable lorsqu'une décision est contestée.

→ [`ConflictOfInterestDetector.cs`](src/domain/GrantFlow.Domain/PeerReview/ConflictOfInterestDetector.cs)

### 2. Normalisation de la sévérité des évaluateurs

Deux évaluateurs attribuent 6,0 et 8,5 à la même proposition. Il ne s'agit habituellement pas d'un désaccord sur la proposition, mais d'une différence dans l'usage de l'échelle. Une moyenne naïve fait couler toute demande ayant croisé l'évaluateur le plus sévère.

GrantFlow normalise les notes de chaque évaluateur par rapport à sa propre distribution, avec des garde-fous explicites : pas de normalisation sous un nombre minimal d'évaluations, ni lorsque la variance est nulle, et la note brute est **toujours rapportée à côté** de la note normalisée, jamais remplacée par elle.

→ [`MeritScoringService.cs`](src/domain/GrantFlow.Domain/PeerReview/MeritScoringService.cs)

### 3. Calendriers de paiement par exercice financier

Un octroi de trois ans commençant à la mi-septembre ne se divise pas en trois versements égaux. Il se répartit sur **quatre** exercices fédéraux (du 1er avril au 31 mars), au prorata des jours, et les cents doivent tomber juste : un calendrier totalisant 149 999,99 $ pour un octroi de 150 000 $ est un billet de conciliation et une constatation de vérification.

→ [`PaymentScheduleGenerator.cs`](src/domain/GrantFlow.Domain/Awards/PaymentScheduleGenerator.cs)

---

## Le bilinguisme par construction

Une livraison bilingue échoue lorsque le français devient une passe de traduction à la fin. Ici, les deux langues officielles sont une contrainte de modélisation dès le premier commit.

| Couche | Comment |
|---|---|
| Modèle de données | L'objet-valeur `LocalizedText` refuse de se construire s'il manque une langue |
| Validation | Chaque règle émet un code et les deux messages; l'interface choisit la langue, jamais la règle |
| Erreurs | Les exceptions de plugiciel s'affichent dans la langue de l'utilisateur, pas dans celle du serveur |
| Tests | Une barrière de compilation échoue si un message destiné à un utilisateur part sans français, ou avec un paramètre non substitué |

Cette dernière ligne a déjà servi : elle a intercepté cinq messages de conflit d'intérêts qui auraient affiché un `{0}` littéral aux évaluateurs.

→ [`BilingualCompletenessTests.cs`](tests/GrantFlow.Domain.Tests/BilingualCompletenessTests.cs)

---

## Exécution

Aucun environnement Dataverse n'est requis.

```bash
dotnet test
```

```bash
npm --prefix src/pcf/merit-score-matrix ci && npm --prefix src/pcf/merit-score-matrix test
```

---

## Licence

MIT — voir [LICENSE](LICENSE).

Ce dépôt n'est ni affilié à un organisme subventionnaire fédéral, ni approuvé par lui, ni dérivé de ses systèmes. Toutes les règles du domaine sont modélisées à partir de pratiques d'administration des subventions publiquement documentées et sont fournies à titre indicatif.
