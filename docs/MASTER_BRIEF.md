# MARBLE & IRON
## Master Game Design and Development Brief

### 1. Project Overview

Marble & Iron is a single-player classical antiquity civilization simulator combining detailed city building, economic simulation, political management, military strategy and territorial expansion.

The game takes place in a procedurally generated fictional world inspired by the civilizations of classical antiquity, including Rome, Greece, Carthage, Egypt, Persia and other Mediterranean civilizations.

The player does not recreate the historical Roman Empire. Instead, the player establishes and develops an original civilization with its own cities, institutions, economy, military, culture and history.

The game should combine the strongest elements of:

- **TheoTown:** Detailed isometric city building and organic urban development.
- **Caesar III:** Classical architecture, population needs and interconnected industries.
- **Imperator: Rome:** Civilization development, population management and territorial expansion.
- **Total War: Rome:** Military organization, regional campaigns and siege warfare.
- **Crusader Kings:** Important individual characters, political relationships and emergent historical narratives.
- **Victoria:** Economic interdependence, social classes and political consequences of economic development.

However, Marble & Iron should develop its own identity rather than attempting to directly replicate these games.

**Working title:** Marble & Iron

**Tagline:** Build cities. Shape civilization. Forge an empire.

**Primary platform:** Mobile, with desktop compatibility.

**Engine:** Unity, subject to confirming the existing technical environment.

**Visual style:** Detailed isometric pixel art with procedurally generated pixel-art character portraits.

---

# PART I — DESIGN PHILOSOPHY

## 2. The Identity of Marble & Iron

The name represents two complementary aspects of civilization.

### Marble

- Architecture
- Urban prosperity
- Culture
- Religion
- Commerce
- Education
- Public infrastructure
- Political institutions
- Diplomacy

### Iron

- Military strength
- Industry
- Engineering
- Resource extraction
- Fortifications
- Territorial expansion
- Logistics
- Strategic power

Neither should be inherently superior.

A wealthy maritime republic should be just as viable as a militaristic territorial empire.

Players should be able to pursue different civilization identities, including:

- Commercial republics
- Territorial empires
- Agricultural kingdoms
- Maritime powers
- Cultural centers
- Religious states
- Diplomatic federations
- Industrial civilizations

The central challenge is not merely whether a civilization can survive. It is whether a civilization can endure the consequences of its own success.

Economic development creates wealthy political elites. Military victories create powerful generals. Expansion creates administrative challenges. Population growth creates demand for infrastructure. Trade creates prosperity but also dependency.

These interactions should generate meaningful challenges naturally.

## 3. Core Design Principles

1. Every major system should interact with other systems.
2. Cities must be actual persistent places, not abstract production centers.
3. Geography should meaningfully influence economic and military decisions.
4. Important characters should have persistent identities and histories.
5. Players should make strategic decisions rather than perform repetitive administrative tasks.
6. Complexity should emerge from simple, interconnected mechanics.
7. The game must remain practical and enjoyable on mobile devices.
8. Progression should not rely on artificial real-world construction timers.
9. No mandatory historical narrative should determine the player's choices.
10. Civilizations should develop recognizable identities over time.
11. Military conquest must not be the only viable expansion strategy.
12. Automation should reduce micromanagement without removing player agency.
13. The simulation should be understandable through clear interfaces and explanations.
14. New systems should only be introduced when they provide meaningful gameplay.

---

# PART II — WORLD AND GEOGRAPHY

## 4. Procedural World Generation

Generate a fictional classical-era world containing geographically distinct regions, independent civilizations and strategically important locations.

The world should support:

- Large continental landmasses
- Mediterranean-style inland seas
- Oceans
- Islands
- Peninsulas
- Mountains
- Navigable rivers
- Lakes
- Fertile valleys
- Forests
- Grasslands
- Deserts
- Wetlands
- Coastal plains

Geography must affect gameplay beyond visual appearance.

Examples:

- River valleys support productive agriculture and large populations.
- Mountains contain valuable minerals and create natural defenses.
- Forested regions provide timber and hunting opportunities.
- Natural harbors support maritime trade and naval development.
- Islands encourage naval specialization.
- Grasslands support livestock and cavalry.
- Arid regions encourage caravan commerce and specialized agriculture.
- Narrow straits and mountain passes create strategically valuable locations.

Resource distribution should encourage regional specialization rather than allowing every settlement to independently produce everything.

Do not finalize arbitrary world dimensions before evaluating gameplay requirements, performance and the relationship between local and regional maps.

## 5. Scales of Gameplay

The game should operate across three interconnected scales.

### Settlement Scale

The player directly manages individual cities.

This includes:

- Buildings
- Roads
- Neighborhoods
- Housing
- Industries
- Markets
- Agricultural land
- Public services
- Fortifications
- Ports
- Local resource distribution

### Regional Scale

The player manages groups of settlements and surrounding territory.

This includes:

- Regional infrastructure
- Trade routes
- Military recruitment
- Resource transportation
- Agricultural regions
- Provincial administration
- Governors
- Defensive networks

### World Scale

The player interacts with other civilizations.

This includes:

- Diplomacy
- Territorial expansion
- Military campaigns
- International commerce
- Alliances
- Naval operations
- Colonization
- Cultural influence

These scales must represent the same persistent simulation.

Cities should not become unrelated abstractions when the player switches to the world map.

---

# PART III — CITY BUILDING

## 6. Settlement Development

The player begins with a modest independent settlement and gradually develops it into a substantial city-state.

Cities should grow organically according to:

- Available housing
- Employment
- Food availability
- Security
- Infrastructure
- Economic opportunities
- Access to goods
- Public services
- Land desirability

The player should control the important urban planning decisions without manually placing every ordinary home or small business.

## 7. Construction Categories

Use a hybrid system combining zoning and directly placed buildings.

### Zone-Based Development

Potential zones include:

- Residential
- Commercial
- Agricultural
- Forestry
- Hunting
- Mining
- Quarrying
- Industrial workshops

Ordinary structures should develop according to demand, terrain, labor availability and available materials.

Buildings should not automatically appear when there is no economic or demographic justification for them.

### Direct Construction

The player should directly place important infrastructure and strategic buildings, including:

- Forums
- Temples
- Administrative buildings
- Public baths
- Granaries
- Warehouses
- Barracks
- Military academies
- Ports
- Shipyards
- Aqueducts
- Reservoirs
- Amphitheaters
- Libraries
- Schools
- Walls
- Towers
- Gates
- Citadels
- Monuments

Roads and infrastructure should allow substantial player control over the appearance and functionality of the city.

## 8. Housing and Urban Development

Housing should evolve according to household wealth and neighborhood conditions.

Potential residential structures include:

- Primitive huts
- Small courtyard houses
- Modest masonry houses
- Artisan residences
- Townhouses
- Insulae-style apartment buildings
- Wealthy urban residences
- Villas
- Aristocratic estates

Housing development should not simply be a universal linear upgrade from small to large.

Dense apartment buildings, wealthy villas and modest houses should serve different populations and different urban functions.

Land value should be influenced by:

- Access to roads
- Employment
- Markets
- Water
- Sanitation
- Safety
- Public services
- Prestige
- Pollution
- Congestion
- Nearby industry

The resulting cities should develop distinct neighborhoods rather than uniform rows of identical buildings.

## 9. Infrastructure

Infrastructure should be one of the defining features of classical civilization.

Important systems include:

### Transportation

- Dirt roads
- Paved roads
- Bridges
- Regional highways
- Commercial ports
- Military roads

### Water

- Wells
- Reservoirs
- Aqueducts
- Fountains
- Water distribution
- Public baths

### Sanitation

- Waste management
- Drainage
- Sewers
- Public hygiene

### Storage and Distribution

- Granaries
- Warehouses
- Market distribution
- Port storage
- Regional supply depots

Major engineering projects should provide substantial economic, demographic and strategic benefits.

Infrastructure must have meaningful construction and maintenance costs.

---

# PART IV — ECONOMICS

## 10. Economic Philosophy

The economy should distinguish between public resources and private economic activity.

The player represents the state, not the direct owner of every household, workshop and commercial enterprise.

The economy should include:

- Households
- Businesses
- Workers
- Merchants
- Landowners
- Markets
- Public institutions
- Foreign trade
- A state treasury

Households provide labor, earn income and consume goods.

Businesses employ workers, purchase inputs, produce goods and sell outputs.

The state collects revenue and spends resources on public construction, administration, infrastructure, military forces and other services.

A simplified private economy should exist alongside the state-controlled economy.

Do not attempt to simulate every individual transaction. Use aggregated economic agents and efficient simulation methods where appropriate.

## 11. Resource System

Use a manageable number of meaningful resources rather than hundreds of unnecessary commodities.

Potential resource categories include:

### Food

- Grain
- Fish
- Meat
- Vegetables
- Olives

### Construction Materials

- Timber
- Clay
- Stone
- Marble
- Bricks

### Industrial Resources

- Iron
- Copper
- Tin
- Charcoal
- Leather

### Consumer Goods

- Bread
- Pottery
- Textiles
- Olive oil

### Luxury Goods

- Wine
- Spices
- Silk
- Jewelry
- Perfume

### Military Goods

- Weapons
- Armor
- Horses
- Siege equipment

This is a candidate resource list, not a requirement to implement every commodity immediately.

Begin with a smaller economically complete resource system and expand it when the additional production chains provide genuine strategic value.

## 12. Production Chains

Industries should convert raw materials into more valuable goods.

Examples:

- Grain → Flour → Bread
- Timber → Charcoal
- Iron ore + Charcoal → Iron
- Iron → Weapons and tools
- Clay → Pottery and bricks
- Olives → Olive oil
- Grapes → Wine
- Wool → Textiles
- Stone extraction → Construction stone
- Marble quarrying → Prestige construction materials

Production should depend on:

- Workers
- Available inputs
- Production capacity
- Technology
- Transportation
- Market demand
- Operating costs

The player should be able to understand why a business or production chain is operating below capacity.

## 13. Markets and Prices

Prices should respond to regional supply and demand.

A poor harvest should naturally increase food prices.

Rising food prices may reduce household spending on other goods, reduce industrial profitability, decrease tax revenues and increase public dissatisfaction.

The player could respond through:

- Imports
- Emergency reserves
- Food subsidies
- Tax relief
- New agricultural investment
- Trade negotiations

Prices should not fluctuate so rapidly that economic planning becomes impossible.

Use understandable, stable and appropriately smoothed economic calculations.

## 14. Government Finances

The state treasury should receive revenue through mechanisms such as:

- Land taxation
- Household taxation
- Commercial taxation
- Trade tariffs
- Tribute
- State-owned industries
- Resource concessions

Government expenditures should include:

- Public construction
- Infrastructure maintenance
- Government salaries
- Military salaries
- Public services
- Subsidies
- Diplomacy
- Military campaigns

Provide a clear financial interface showing revenues, expenses, budget balances and meaningful trends.

The player should understand whether a financial problem is structural or temporary.

## 15. Trade

Trade should be essential to the development of larger civilizations.

Civilizations should specialize according to their geography, resources and technology.

Trade routes should have:

- Origins
- Destinations
- Transport capacity
- Travel time
- Transportation costs
- Security
- Available goods

Trade should occur through:

- Land caravans
- Roads
- Navigable rivers
- Maritime shipping

Trade routes can be disrupted by warfare, piracy, blockades and political disputes.

A civilization dependent on imported grain should face serious strategic consequences if its maritime trade is interrupted.

---

# PART V — POPULATION AND SOCIETY

## 16. Population

Population growth should depend on:

- Food security
- Housing
- Employment
- Health
- Public services
- Safety
- Migration
- Economic opportunity

Population should decline under severe famine, disease, prolonged warfare or sustained economic deterioration.

Use an efficient aggregated household simulation rather than requiring every citizen to be a fully autonomous AI agent.

## 17. Social Classes

Begin with four broad economic classes.

### Common Population

Agricultural workers, laborers and lower-income households.

### Working Citizens

Skilled workers, craftsmen and established urban households.

### Merchants

Commercially successful individuals and business owners.

### Aristocracy

Wealthy landowners, influential families and political elites.

These classes should differ in:

- Wealth
- Housing preferences
- Consumption
- Education
- Employment
- Tax contributions
- Political influence

Social mobility should be possible.

Economic prosperity should create opportunities for households to accumulate wealth, improve their living conditions and enter higher social classes.

Do not treat economic class and citizenship as the same concept.

## 18. Citizenship and Legal Status

Citizenship should be one of the defining mechanics separating Marble & Iron from generic historical city builders.

Potential legal statuses include:

- Full citizens
- Residents with limited political rights
- Foreign residents
- Provincial subjects

Citizenship can influence:

- Political participation
- Military eligibility
- Tax obligations
- Access to public benefits
- Social integration
- Loyalty to the state

Granting citizenship to conquered populations may improve integration and recruitment while reducing the relative privileges of existing citizens.

Historical systems of coerced labor may eventually be represented abstractly if appropriate, but must not be implemented without a clear, considered design for their gameplay and social consequences.

## 19. Public Satisfaction

Public satisfaction should reflect actual conditions rather than an arbitrary happiness number.

Important factors include:

- Food affordability
- Housing
- Employment
- Taxes
- Safety
- Health
- Public services
- Political rights
- Economic inequality
- Religious and cultural expectations

Different social groups may respond differently to government decisions.

High taxes on wealthy merchants may improve public finances while creating opposition among commercial elites.

A prosperous civilization should still be capable of experiencing political instability.

---

# PART VI — CHARACTERS AND POLITICS

## 20. Important Characters

Characters should be persistent individuals who contribute to the history of the civilization.

The game does not require a unique personality for every ordinary citizen.

Instead, simulate a manageable pool of important characters, including:

- Governors
- Generals
- Magistrates
- Merchants
- Priests
- Diplomats
- Aristocratic families
- Other influential officials

Characters should possess:

- Names
- Ages
- Portraits
- Backgrounds
- Skills
- Experience
- Personal wealth
- Political influence
- Loyalty
- Ambitions
- Relationships
- Current appointments

Keep character management understandable and avoid excessive statistics.

## 21. Character Archetypes

The approved portrait generator currently contains five visual archetypes.

### Aristocrat

Suitable for governors, magistrates and political officials.

### Military

Suitable for generals, commanders and military officials.

### Merchant

Suitable for commercial leaders, financial officials and influential business owners.

### Religious

Suitable for priests and religious officials.

### Diplomat

Suitable for ambassadors, envoys and foreign-affairs officials.

Visual archetypes should not permanently determine a character's abilities or political career.

A character may change positions and receive appropriate clothing while retaining their underlying facial identity.

## 22. Character Attributes

Begin with five principal attributes:

- Administration
- Commerce
- Military
- Diplomacy
- Influence

Additional state variables may include loyalty, ambition, wealth, experience and age.

Skills should influence actual performance.

For example:

- Administration affects governance and efficiency.
- Commerce affects economic management and trade.
- Military affects command effectiveness.
- Diplomacy affects negotiations.
- Influence affects political support and institutional power.

Avoid introducing redundant attributes that do not produce distinct gameplay effects.

## 23. Character Lifecycle

Characters should:

- Enter public life
- Gain experience
- Acquire wealth
- Receive appointments
- Change occupations
- Develop relationships
- Age
- Retire
- Die

The player should encounter new generations of characters throughout a campaign.

Portraits should update naturally as characters age.

Important individuals should retain recognizable identities throughout their lives.

## 24. Integrate Roman Character Creator V63

The approved character generator is provided as:

- roman_character_creator_v63.html
- roman_portrait_assets_v63.zip

These files contain the established appearance system and approved sprite artwork.

The HTML is the reference implementation for appearance generation and portrait rendering.

The ZIP contains the individual sprite assets and appearance data.

Do not redesign the artwork.

Port the appearance system into a reusable Unity-compatible character portrait module.

### Preserve the Existing Assets

The generator includes:

- 154 approved sprite assets
- Native 48 × 48 pixel resolution
- Five visual archetypes
- Fifteen outfits
- Fifteen headwear options
- Nine hairstyles
- Ten facial hair options
- Multiple skin tones
- Hair color variations
- Eyes and eyebrows
- Age-related appearance layers
- Headwear-specific fitted hair
- Clothing color customization
- Automatic headwear color coordination

### Rendering Requirements

- Preserve the original layer ordering.
- Preserve transparency.
- Preserve the original palette-mapping rules.
- Preserve approved hairstyles and facial hair.
- Preserve the exact fitted hair behavior for headwear.
- Preserve the matching of military helmet metals to armor.
- Preserve matching horsehair crest colors.
- Preserve fixed metallic, gemstone, foliage and other material colors according to V63.
- Preserve all recent hair texture and stubble improvements.
- Use point filtering.
- Disable inappropriate mipmaps and lossy texture compression.
- Avoid anti-aliasing and fractional sprite scaling artifacts.

### Character Appearance Data

Store appearance parameters separately from character gameplay data.

Appearance data should include the existing V63 identifiers and necessary color parameters.

Use deterministic generation based on a stored character seed and persistent appearance parameters.

A character's portrait must remain consistent after saving and loading.

Changing a character's job should be capable of changing their clothing and headwear without randomly changing their face, hair or other identity characteristics.

### Randomization

Preserve the approved randomization behavior.

Headwear probabilities:

- No headwear: 50%.
- Compatible headwear option one: approximately 16.67%.
- Compatible headwear option two: approximately 16.67%.
- Compatible headwear option three: approximately 16.67%.

Available colors and compatible appearance choices should follow the V63 selection rules.

### Runtime Integration

The portrait system should support:

- Character cards
- Government menus
- Governor appointment screens
- Army management
- Diplomatic negotiations
- Merchant interfaces
- Character histories
- Age progression
- Character inspection

Use portrait caching to avoid unnecessary recomposition every frame.

Do not require a browser, WebView, external server or live image-generation service to create in-game portraits.

Provide an internal Unity test scene or equivalent development tool for verifying the portrait combinations.

Compare the Unity-rendered outputs against the original V63 generator.

## 25. Government

The player represents the enduring state rather than necessarily representing one immortal ruler or dynasty.

Potential government forms include:

- Monarchy
- Republic
- Oligarchy
- Democracy
- Theocracy
- Dictatorship
- Imperial government

Different governments should change how political power is distributed.

Government types should influence:

- Appointment procedures
- Political legitimacy
- Succession
- Legal authority
- Political participation
- Distribution of influence
- Institutional stability

Government should evolve through reforms, political developments and historical circumstances rather than a simplistic upgrade sequence.

## 26. Provincial Administration

As the civilization expands, direct management of every settlement should become increasingly impractical.

Players should be able to appoint governors and establish regional administrative priorities.

Potential priorities include:

- Agriculture
- Commerce
- Industrial development
- Infrastructure
- Military preparedness
- Public satisfaction
- Fiscal efficiency

Governors should have meaningful effects without becoming a source of constant micromanagement.

The player should retain the ability to directly inspect and manage individual settlements.

## 27. Political Competition

Important characters should accumulate political influence through their activities.

Examples:

- A successful general becomes popular with soldiers.
- A wealthy merchant gains influence through commerce.
- A priest gains influence through religious institutions.
- A governor gains support through prosperity and effective administration.
- An aristocrat finances public infrastructure to gain prestige.

These individuals may develop competing interests.

Political problems should arise naturally from character relationships, institutions, economic developments and government decisions.

Avoid constantly interrupting the player with unnecessary political event windows.

---

# PART VII — MILITARY AND COMBAT

## 28. Military Philosophy

Combat should combine persistent military formations, campaign-level strategy and meaningful local battles.

The military is a permanent institution rather than simply a collection of disposable soldiers.

Military strength should depend on:

- Manpower
- Training
- Equipment
- Organization
- Experience
- Morale
- Leadership
- Supplies
- Terrain
- Technology

The player should face real economic trade-offs when maintaining and deploying military forces.

## 29. Army Organization

Military forces should be organized into persistent formations.

Possible hierarchy:

- Army
- Legion or equivalent major formation
- Cohort or equivalent subordinate formation
- Specialized auxiliary units

These names should be adaptable to different civilizations and military doctrines.

Do not require every civilization to use a historically Roman military structure.

Formations should possess persistent:

- Names
- Commanders
- Strength
- Experience
- Recruitment history
- Equipment quality
- Morale
- Combat history

A formation established early in the campaign should potentially remain in service for generations.

Avoid simulating every soldier as a complex independent decision-making agent.

## 30. Recruitment

Possible military systems include:

- Citizen militia
- Conscription
- Professional standing armies
- Mercenaries
- Regional auxiliaries

Each should have different economic and political consequences.

Military recruitment should affect:

- Available workforce
- Population
- State expenses
- Equipment demand
- Training capacity
- Political stability

Professional soldiers should require ongoing wages and supplies.

## 31. Military Unit Types

Potential unit categories include:

- Light infantry
- Heavy infantry
- Spearmen
- Pikemen
- Archers
- Slingers
- Light cavalry
- Heavy cavalry
- Military engineers
- Siege artillery
- Regional specialized units
- War elephants where geographically appropriate

Each type should have a meaningful tactical purpose.

Avoid creating many nearly identical units distinguished only by increasingly large damage statistics.

Military technologies should support different doctrines and army compositions.

## 32. Field Battles

Field combat should operate at the formation level.

The intended experience is between completely automated combat and a complex tactical battle simulator.

Players should be able to determine:

- Army composition
- Initial deployment
- Formation
- Engagement strategy
- Reserves
- Command priorities
- Retreat decisions

Potential formation orders include:

- Advance
- Hold position
- Defend
- Reinforce
- Flank
- Retreat

Units should operate semi-autonomously according to their orders and battlefield circumstances.

Terrain should matter.

Important terrain effects include:

- High ground
- Forests
- Rivers
- Rough terrain
- Open plains
- Narrow passages
- Defensive positions

The player should not need to individually control hundreds of soldiers.

The interface must remain practical for touchscreen devices.

## 33. Military Logistics

Military logistics should be one of the central strategic mechanics.

Armies require:

- Food
- Wages
- Equipment
- Replacement manpower
- Animal fodder where appropriate
- Siege and engineering materials

Supply networks should depend on:

- Friendly settlements
- Roads
- Supply depots
- Ports
- Transportation capacity
- Distance
- Enemy interference

Unsupported armies should gradually experience declining readiness, morale, movement capability and effectiveness.

Supply should be understandable and visible through the interface.

Do not make logistics an exercise in manually moving individual food carts.

## 34. Military Infrastructure

Allow armies to establish military infrastructure beyond permanent city defenses.

Potential structures include:

- Marching camps
- Military forts
- Watchtowers
- Supply depots
- Military roads
- Temporary field fortifications
- Military harbors

These structures should support regional control, reconnaissance, logistics and defensive operations.

---

# PART VIII — SIEGE WARFARE

## 35. Core Siege Philosophy

Siege warfare is one of the defining features of Marble & Iron.

**Players must fight over the actual cities that have been constructed during normal gameplay.**

Do not replace a city's real layout with an unrelated generic battlefield.

City construction and military defense must be interconnected.

If a player builds walls around a mountain pass, places a gate beside a river or protects a harbor with fortifications, those decisions must matter during a siege.

The settlement's actual:

- Terrain
- Streets
- Walls
- Gates
- Towers
- Buildings
- Harbor
- Defensive positions

should determine the characteristics of the siege battlefield.

For technical reasons, a combat-specific representation of the settlement may be used internally, provided it preserves the real city layout, terrain, relevant obstacles and persistent consequences.

## 36. Defensive Construction

Players should be able to construct:

- Timber palisades
- Earthen ramparts
- Stone walls
- Reinforced walls
- Defensive towers
- Fortified gates
- Defensive ditches
- Citadels
- Harbor fortifications
- Defensive artillery positions

Walls should form connected defensive networks.

Defensive structures should support:

- Individual damage states
- Repair
- Upgrading
- Destruction
- Breaches
- Troop positioning

Soldiers should be able to occupy suitable walls, towers and gates.

Natural terrain should complement constructed defenses.

A settlement should not require a complete artificial wall around terrain that already functions as a meaningful natural barrier.

## 37. Siege Equipment

Classical-era offensive siege equipment may include:

- Scaling ladders
- Battering rams
- Covered battering rams
- Siege towers
- Torsion catapults
- Ballistae
- Mobile protective structures
- Engineering equipment

Defensive capabilities may include:

- Archers
- Slingers
- Defensive artillery
- Dropped stones
- Historically appropriate incendiary defenses

Avoid equipment inappropriate for the classical setting, including later medieval trebuchets and gunpowder artillery.

The availability of siege equipment should depend on technology, materials and military engineering capability.

## 38. Siege Engineering

Military engineering should distinguish classical siege warfare from a simple attack against a city wall.

Allow attacking armies to establish:

- Siege camps
- Defensive trenches
- Temporary ramparts
- Supply depots
- Siege equipment construction areas
- Siege ramps
- Encirclement fortifications

These structures should require time, manpower and materials within the game simulation.

They should have meaningful effects on the siege rather than serving as decorative objects.

## 39. Siege Strategies

Players should have three broad approaches to capturing a fortified settlement.

### Direct Assault

Attempt to breach defenses or storm the city.

Advantages:

- Potentially rapid victory.
- Less time spent maintaining the besieging army.

Disadvantages:

- High casualties.
- Significant structural damage.
- Greater risk against well-designed defenses.

### Engineering-Based Siege

Use siege equipment and military engineering to weaken defenses before assaulting.

Advantages:

- More controlled assault conditions.
- Potentially lower troop casualties.

Disadvantages:

- Material costs.
- Construction time.
- Exposure to relief armies and counterattacks.

### Blockade and Surrender

Encircle the city and disrupt access to supplies.

Advantages:

- Potentially captures more infrastructure intact.
- May avoid major direct combat losses.

Disadvantages:

- Long campaign.
- High military upkeep.
- Potential humanitarian and political consequences.
- Vulnerability to outside intervention.

The player should be able to change strategies as circumstances evolve.

## 40. Local Siege Battles

During direct assaults, attackers should operate on the actual settlement battlefield.

Players should be able to:

- Assign formations to objectives.
- Target gates and wall sections.
- Position siege equipment.
- Establish assault directions.
- Deploy reserves.
- Reinforce threatened positions.
- Withdraw formations.
- Exploit accessible breaches.

Defenders should be able to:

- Position troops on defensive structures.
- Reinforce threatened sections.
- Deploy reserves.
- Counterattack outside the walls.
- Defend important streets and civic structures.
- Fall back to fortified positions.

Use high-level commands suitable for mobile rather than individual soldier micromanagement.

The combat system should account for congestion, accessible paths and obstacles.

Defensive structures must influence pathfinding appropriately.

## 41. Siege Supplies

A besieged city should consume its existing food reserves.

Relevant factors include:

- Stored food
- Population
- Garrison size
- Water availability
- Remaining trade access
- Control of surrounding territory
- Access to a harbor
- Outside relief forces

Encirclement must affect actual supply access.

A blockade should not magically remove every resource from the city.

Coastal settlements may continue receiving maritime supplies unless their harbor or sea routes are effectively blockaded.

## 42. Siege Resolution

Possible siege outcomes include:

- Successful defense
- Attacker withdrawal
- Negotiated surrender
- Occupation
- Annexation
- Destruction of specific defensive structures
- Temporary loss of infrastructure
- Relief by another army

The city must remain persistent following the siege.

Destroyed structures should remain damaged until repaired.

Captured settlements should retain their underlying population, buildings, economy and geography.

Conquering a city should create administrative and economic consequences rather than instantly converting it into a fully integrated settlement.

---

# PART IX — NAVAL SYSTEMS

## 43. Maritime Gameplay

Naval warfare and maritime commerce should be important components of the classical setting.

Navies should support:

- Protection of merchant shipping
- Coastal defense
- Military transportation
- Supply transportation
- Reconnaissance
- Naval blockades
- Control of strategic waterways
- Amphibious operations

Potential ship categories include:

- Light patrol vessels
- War galleys
- Heavy warships
- Merchant vessels
- Military transports

Naval forces should require suitable ports, trained crews, construction materials and ongoing maintenance.

## 44. Naval Combat

Initially prioritize strategic naval simulation over complex real-time ship combat.

Naval engagements should account for:

- Fleet composition
- Crew experience
- Commander ability
- Ship condition
- Positioning
- Weather and sea conditions where appropriate
- Supply availability

Naval superiority should provide economic and territorial influence.

A maritime civilization should be capable of remaining competitive against a larger land-based civilization.

---

# PART X — DIPLOMACY AND EXPANSION

## 45. Independent Civilizations

The world should contain competing AI-controlled civilizations and independent settlements.

These civilizations should develop their own:

- Economies
- Cities
- Governments
- Characters
- Military forces
- Trade relationships
- Territorial ambitions

AI behavior should emerge from strategic priorities, opportunities and constraints.

Avoid giving rival civilizations arbitrary unlimited resources unless required for explicitly defined difficulty settings.

## 46. Diplomatic Relationships

Diplomacy should involve more than a single friendship statistic.

Track understandable dimensions such as:

- General relations
- Trust
- Fear or perceived threat
- Economic dependency
- Political influence

Potential agreements include:

- Trade agreements
- Defensive alliances
- Nonaggression agreements
- Military access
- Tribute
- Resource concessions
- Territorial agreements
- Protectorate arrangements

Diplomats should influence negotiations.

An economically dependent civilization may maintain commercial relations even when political relations are poor.

## 47. Territorial Expansion

Expansion should occur through multiple methods.

### Military Conquest

Capture settlements and occupy territory.

### Colonization

Establish new settlements in strategically valuable regions.

### Diplomatic Integration

Negotiate political unions, protectorates or incorporation.

### Commercial Influence

Develop economic dependency and strategic relationships.

### Cultural Influence

Attract neighboring populations and elites through prosperity, prestige and institutions.

Expansion should create ongoing responsibilities.

Larger territories require greater administrative capacity, infrastructure, security and political integration.

## 48. Provincial Integration

Newly acquired settlements should not become immediately identical to the original homeland.

Important factors include:

- Local culture
- Political loyalty
- Citizenship
- Existing institutions
- Economic disruption
- War damage
- Governor effectiveness
- Tax policies

Players may choose between direct rule, greater local autonomy and gradual integration.

---

# PART XI — TECHNOLOGY AND CULTURE

## 49. Technology

Avoid a rigid progression in which every civilization must pass through exactly the same historical eras.

Instead, develop interconnected research and development trees.

Suggested branches:

### Agriculture

Food production, irrigation, storage and agricultural efficiency.

### Engineering

Construction, masonry, surveying, roads, aqueducts and infrastructure.

### Economics

Currency, commerce, manufacturing, shipping and trade institutions.

### Military

Equipment, formations, training, fortifications and siege engineering.

### Governance

Administration, taxation, law, citizenship and public institutions.

### Culture

Education, religion, literature, architecture and civic prestige.

Technologies should have meaningful prerequisites and benefits.

Technology may spread through trade, migration, diplomacy and conquest.

Civilizations should be capable of developing different technological strengths.

## 50. Architectural Progression

Visual development should reflect local wealth, technology, available materials and culture.

Potential development stages include:

- Primitive timber and earthen structures
- Early masonry and terracotta construction
- Organized classical urban architecture
- Advanced civic engineering
- Monumental marble architecture

These are architectural development levels rather than mandatory universal historical eras.

Poor neighborhoods and wealthy districts should continue to coexist.

## 51. Religion

Religion should influence civic identity, social cohesion and political legitimacy.

Potential mechanics include:

- Temples
- Patron deities
- Priestly offices
- Religious festivals
- Sacred sites
- Religious traditions

Religious institutions should provide understandable social and political effects.

Avoid supernatural mechanics unless deliberately introduced as an optional fictional setting feature.

## 52. Culture and Prestige

Cultural development should be influenced by:

- Architecture
- Education
- Public institutions
- Literature
- Religion
- Festivals
- Monumental construction
- International exchange

Prestigious civilizations may attract migrants, merchants and foreign political influence.

Culture should provide a peaceful form of competition.

---

# PART XII — TIME AND HISTORICAL NARRATIVE

## 53. Campaign Time

Campaigns should support multiple generations of characters and the long-term development of civilization.

A potential campaign may span several centuries.

The exact time scale should be determined through testing.

Players should have:

- Pause
- Normal speed
- Accelerated simulation speeds

Important combat and administrative events should remain manageable at different speeds.

## 54. Civilization Chronicle

Record significant events automatically.

Examples:

- Settlement foundations
- Major construction projects
- Government reforms
- Important appointments
- Wars
- Battles
- Siege victories
- Trade agreements
- Famines
- Territorial acquisitions
- Character births and deaths where relevant
- Cultural achievements

Characters and military formations should also have individual histories.

The chronicle should emerge from actual gameplay.

The intended result is that players remember their civilizations as historical entities rather than simply collections of statistics.

## 55. Victory and Long-Term Goals

Avoid forcing every campaign to end through military domination.

Potential accomplishments include:

- Establishing a large territorial empire
- Becoming a leading commercial civilization
- Constructing monumental architecture
- Developing advanced public institutions
- Establishing lasting peace
- Creating a powerful cultural center
- Maintaining prosperity across multiple generations

Consider optional scenarios and objectives, but preserve a substantial sandbox mode.

---

# PART XIII — VISUAL DIRECTION

## 56. Art Style

Use a cohesive, detailed isometric pixel-art style.

Important characteristics include:

- Warm limestone
- Marble
- Terracotta rooftops
- Timber
- Bronze
- Muted classical color palettes
- Distinct architectural silhouettes
- Readable buildings at gameplay scale
- Consistent directional lighting
- Clean sprite boundaries
- Crisp pixel scaling

Cities should feel vibrant and architecturally coherent.

Avoid generic medieval buildings with superficial Roman decorations.

Architectural assets should reflect their actual functions and cultural inspiration.

## 57. Regional Visual Identity

Different civilizations and geographic regions should eventually support distinctive architecture.

Potential influences include:

- Roman and Italic
- Greek and Hellenistic
- Punic and North African
- Egyptian
- Persian and Eastern Mediterranean
- Northern tribal cultures

Do not attempt to create every cultural asset set during the initial development milestone.

Begin with a cohesive classical Mediterranean visual identity.

Build a flexible architecture capable of supporting additional regional styles later.

## 58. Interface Style

The interface should use:

- Charcoal and dark stone backgrounds
- Warm ivory text
- Muted gold accents
- Restrained classical ornamentation
- Clear iconography
- High contrast
- Readable typography

The interface should feel like an elegant classical strategy game rather than a generic mobile application.

The character portraits should become an important part of the game's visual identity.

---

# PART XIV — MOBILE DESIGN

## 59. Mobile-First Requirements

Marble & Iron should be designed for mobile from the beginning.

Do not build a desktop interface and attempt to shrink it later.

Support:

- Touch-based camera movement
- Pinch zoom
- Appropriate rotation controls
- Clear selection indicators
- Large touch targets
- Context-sensitive actions
- Collapsible information panels
- Minimal obstruction of the city view
- Readable resource indicators
- Safe-area handling
- Efficient portrait rendering

Landscape orientation is a sensible initial assumption for detailed city building, but evaluate it through actual usability testing.

## 60. Interaction Philosophy

The main gameplay view should remain visible during ordinary construction and management tasks.

Potential major interface sections include:

- Construction
- Economy
- Population
- Government
- Military
- Trade
- Diplomacy
- World map

Do not display every system simultaneously.

Menus should progressively reveal information as the player needs it.

Important decisions should have clear explanations and consequences.

Avoid unnecessary confirmation dialogs for reversible actions.

## 61. Combat Interface

Combat controls should prioritize:

- Formation selection
- Group commands
- Strategic objectives
- Readable troop status
- Clear movement indicators
- Pause or slowed simulation where appropriate

Do not require mouse precision, keyboard shortcuts or constant multi-unit micromanagement.

---

# PART XV — TECHNICAL ARCHITECTURE

## 62. Unity Architecture

Use a modular architecture with clear separation between:

- Simulation
- Presentation
- User interface
- World generation
- Construction
- Economy
- Population
- Characters
- Government
- Military
- Diplomacy
- Persistence
- Asset management

Prefer deterministic, testable simulation systems.

Avoid tightly coupling the underlying game state to Unity GameObjects.

Do not introduce unnecessary architectural complexity simply to anticipate hypothetical future features.

## 63. Simulation and Performance

Mobile performance is a fundamental constraint.

Use appropriate techniques such as:

- Chunked world simulation
- Sprite atlases
- Object pooling
- View frustum culling
- Dirty-state updates
- Aggregated population calculations
- Cached character portraits
- Spatial indexing
- Data-oriented processing where justified
- Lower-frequency simulation for distant settlements

The game should not instantiate every citizen, building and soldier across the entire world as an independently updating Unity object.

Settlements should have different simulation detail levels depending on their relevance and whether they are currently visible.

These detail levels must preserve meaningful economic and demographic consistency.

## 64. Saving and Loading

Save files must preserve:

- Procedural world generation seeds
- Settlement layouts
- Building states
- Resources
- Population
- Economic state
- Characters
- Character appearances
- Government institutions
- Diplomatic relationships
- Military formations
- Territorial ownership
- Historical records

Support versioned save data.

Implement automatic saving and appropriate recovery from interrupted saves.

Do not depend on permanent internet connectivity for core single-player gameplay.

## 65. Data-Driven Content

Buildings, resources, technologies, military units and other content should be defined through maintainable data structures.

Avoid hardcoding every individual content item into unrelated gameplay systems.

Support:

- Consistent identifiers
- Validation
- Extensible definitions
- Versioning
- Reusable behavior
- Automated tests

Art assets should be replaceable without rewriting the corresponding simulation logic.

---

# PART XVI — DEVELOPMENT ROADMAP

## 66. Milestone Zero: Project Foundation

Before substantial implementation:

1. Inspect the current development environment and repository.
2. Determine whether this project should use a fresh Unity project or selected reusable technical components.
3. Review the V63 character generator and asset package.
4. Establish the project architecture.
5. Document the intended simulation model.
6. Establish the art and asset standards.
7. Define mobile performance goals.
8. Establish automated testing.
9. Create a maintained development roadmap.

Do not automatically inherit old gameplay decisions from unrelated projects.

Technical components may be reused only when they support the new design.

## 67. Milestone One: Playable Settlement

Create a small but genuinely playable city-building experience.

Include:

- Procedural local terrain
- Camera controls
- Building placement
- Roads
- Housing
- Basic agricultural production
- Food consumption
- Population growth
- Employment
- Resource storage
- Basic construction costs
- Save and load
- Mobile-compatible interface

The player should be able to establish a functioning settlement and grow it into a small town.

Do not implement advanced empire mechanics before this foundational experience is enjoyable.

## 68. Milestone Two: Economy and Urban Development

Introduce:

- Additional production chains
- Private businesses
- Household income
- Markets
- Taxation
- Government expenses
- Economic statistics
- Land value
- Housing development
- Infrastructure

Establish a stable and understandable economy before adding large-scale international trade.

## 69. Milestone Three: Characters and Government

Introduce:

- V63 portrait integration
- Persistent characters
- Character generation
- Aging
- Government appointments
- Character attributes
- Character histories
- Political influence
- Basic government institutions

The character system should be integrated into gameplay rather than functioning as a separate portrait editor.

## 70. Milestone Four: Local Defense and Combat

Introduce:

- Military recruitment
- Training
- Persistent formations
- Military upkeep
- Walls
- Gates
- Towers
- Defensive positioning
- Basic formation combat
- Combat pathfinding

Establish a functional military simulation before implementing major campaigns.

## 71. Milestone Five: Siege Warfare

Introduce:

- Actual settlement-based siege battles
- Destructible defenses
- Breaches
- Siege equipment
- Siege engineering
- Local combat objectives
- City supply disruption
- Persistent structural damage
- Occupation and surrender

Test siege warfare extensively on different player-created city layouts.

This system is a core feature, not an optional late-development addition.

## 72. Milestone Six: Regional World

Introduce:

- World map
- Multiple settlements
- Regional resources
- Territorial ownership
- Governors
- Provincial administration
- Regional transportation
- Trade routes

Ensure that multiple settlements remain persistent without excessive mobile performance costs.

## 73. Milestone Seven: Diplomacy and Campaign Warfare

Introduce:

- Independent rival civilizations
- International commerce
- Diplomacy
- Army movement
- Military logistics
- Regional campaigns
- Conquest
- Provincial integration
- Colonization

## 74. Milestone Eight: Naval Development

Introduce:

- Ports
- Shipbuilding
- Merchant fleets
- Naval forces
- Maritime supply
- Blockades
- Naval transportation
- Naval warfare

## 75. Milestone Nine: Civilization Depth

Expand:

- Government types
- Political factions
- Citizenship
- Social mobility
- Religion
- Culture
- Technology trees
- Monumental architecture
- Generational histories
- Alternative civilization strategies

## 76. Milestone Ten: Balancing and Release Preparation

Prioritize:

- Mobile optimization
- Save reliability
- AI competence
- Accessibility
- Tutorial development
- Economic balancing
- Military balancing
- Interface refinement
- Art consistency
- Performance testing
- Long-duration simulation testing

---

# PART XVII — DEVELOPMENT STANDARDS

## 77. Testing Requirements

Maintain automated tests for major simulation systems.

Potential tests include:

- Population cannot become invalid.
- Resource inventories cannot unintentionally become negative.
- Construction consumes the correct resources.
- Production respects labor and input availability.
- Economic transactions remain consistent.
- Character appearances remain consistent after save and load.
- Portrait rendering matches the approved reference generator.
- Recruitment respects available manpower.
- Military upkeep is correctly applied.
- Walls and gates influence pathfinding.
- Destroyed defenses create appropriate breaches.
- Siege damage persists after battles.
- Captured cities retain their underlying state.
- World generation is reproducible.
- Save files restore the complete simulation state.

Conduct extended simulation runs to identify economic instability, population failures and performance degradation.

## 78. Documentation

Maintain project documentation covering:

- Project vision
- Game design decisions
- Current development milestone
- Simulation rules
- Resource definitions
- Building definitions
- Character system
- Combat system
- Siege warfare
- Technical architecture
- Art standards
- Known limitations
- Testing procedures
- Development priorities

Distinguish approved design decisions from provisional proposals.

Do not silently change important design decisions.

## 79. Working Practices

When implementing a feature:

1. Inspect relevant existing systems.
2. Identify dependencies.
3. Establish the smallest complete implementation.
4. Integrate it into gameplay.
5. Test expected behavior.
6. Test relevant edge cases.
7. Evaluate mobile usability.
8. Update documentation.
9. Record outstanding issues.

Do not report a system as finished merely because the code compiles.

Do not generate placeholder systems that cannot meaningfully interact with the rest of the game.

Do not unnecessarily rewrite functioning systems.

Preserve the approved character artwork and other approved assets.

---

# PART XVIII — INITIAL ASSIGNMENT

## 80. What You Should Do First

Treat this document as the foundational vision for a new game called Marble & Iron.

Do not attempt to implement every system described here simultaneously.

Your first assignment is to:

1. Review the complete project brief.
2. Inspect the available Unity environment and existing repository, if one is provided.
3. Inspect both V63 portrait generator files.
4. Identify which existing technical components, if any, are worth retaining.
5. Propose a coherent architecture specifically for Marble & Iron.
6. Identify major technical and gameplay risks.
7. Create a detailed development plan for the first playable settlement.
8. Establish how the character portrait system will be integrated.
9. Establish a scalable design for actual settlement-based siege warfare.
10. Identify the minimum set of simulation systems required for a compelling first release.
11. Create foundational project documentation.

Do not treat provisional resource lists, army sizes, world dimensions or balancing numbers as final.

Prioritize simple, extensible systems that can be evaluated through playable prototypes.

The first implementation should establish the foundation of a genuinely enjoyable mobile classical civilization game.

The eventual goal is a civilization simulator in which the player's cities, economy, military, political institutions and characters interact to create a unique history.

**Marble & Iron is not merely about constructing an empire. It is about constructing a civilization capable of enduring its own success.**