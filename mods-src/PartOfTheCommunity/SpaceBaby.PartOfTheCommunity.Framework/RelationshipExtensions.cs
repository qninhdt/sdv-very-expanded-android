namespace SpaceBaby.PartOfTheCommunity.Framework;

public static class RelationshipExtensions
{
	public static Relationship GetInverse(this Relationship relationship, bool sourceIsMale)
	{
		switch (relationship)
		{
		case Relationship.Brother:
		case Relationship.Sister:
			return (!sourceIsMale) ? Relationship.Sister : Relationship.Brother;
		case Relationship.HalfBrother:
		case Relationship.HalfSister:
			return sourceIsMale ? Relationship.HalfBrother : Relationship.HalfSister;
		case Relationship.Son:
		case Relationship.Daughter:
			return sourceIsMale ? Relationship.Father : Relationship.Mother;
		case Relationship.StepSon:
		case Relationship.StepDaughter:
			return sourceIsMale ? Relationship.StepFather : Relationship.StepMother;
		case Relationship.Father:
		case Relationship.Mother:
			return sourceIsMale ? Relationship.Son : Relationship.Daughter;
		case Relationship.StepFather:
		case Relationship.StepMother:
			return sourceIsMale ? Relationship.StepSon : Relationship.StepDaughter;
		case Relationship.Grandfather:
		case Relationship.Grandmother:
			return sourceIsMale ? Relationship.Grandson : Relationship.Granddaughter;
		case Relationship.GreatGrandfather:
		case Relationship.GreatGrandmother:
			return sourceIsMale ? Relationship.GreatGrandson : Relationship.GreatGranddaughter;
		case Relationship.Grandson:
		case Relationship.Granddaughter:
			return sourceIsMale ? Relationship.Grandfather : Relationship.Grandmother;
		case Relationship.GreatGrandson:
		case Relationship.GreatGranddaughter:
			return sourceIsMale ? Relationship.GreatGrandfather : Relationship.GreatGrandmother;
		case Relationship.Husband:
		case Relationship.Wife:
			return sourceIsMale ? Relationship.Husband : Relationship.Wife;
		case Relationship.FatherInLaw:
		case Relationship.MotherInLaw:
			return sourceIsMale ? Relationship.SonInLaw : Relationship.DaughterInLaw;
		case Relationship.BrotherInLaw:
		case Relationship.SisterInLaw:
			return sourceIsMale ? Relationship.BrotherInLaw : Relationship.SisterInLaw;
		case Relationship.SonInLaw:
		case Relationship.DaughterInLaw:
			return sourceIsMale ? Relationship.FatherInLaw : Relationship.MotherInLaw;
		case Relationship.Aunt:
		case Relationship.Uncle:
			return sourceIsMale ? Relationship.Nephew : Relationship.Niece;
		case Relationship.Niece:
		case Relationship.Nephew:
			return sourceIsMale ? Relationship.Uncle : Relationship.Aunt;
		case Relationship.Godfather:
		case Relationship.Godmother:
			return sourceIsMale ? Relationship.Godson : Relationship.Goddaughter;
		case Relationship.Godson:
		case Relationship.Goddaughter:
			return sourceIsMale ? Relationship.Godfather : Relationship.Godmother;
		case Relationship.Cousin:
			return Relationship.Cousin;
		case Relationship.Friend:
			return Relationship.Friend;
		case Relationship.WarTorn:
			return Relationship.WarTorn;
		default:
			return relationship;
		}
	}

	public static bool TryGetMarriageDerivedRelationship(this Relationship spouseRelation, bool playerIsMale, out Relationship playerToRelative, out Relationship relativeToPlayer)
	{
		switch (spouseRelation)
		{
		case Relationship.Father:
		case Relationship.StepFather:
			playerToRelative = Relationship.FatherInLaw;
			relativeToPlayer = (playerIsMale ? Relationship.SonInLaw : Relationship.DaughterInLaw);
			return true;
		case Relationship.Mother:
		case Relationship.StepMother:
			playerToRelative = Relationship.MotherInLaw;
			relativeToPlayer = (playerIsMale ? Relationship.SonInLaw : Relationship.DaughterInLaw);
			return true;
		case Relationship.Brother:
		case Relationship.HalfBrother:
			playerToRelative = Relationship.BrotherInLaw;
			relativeToPlayer = (playerIsMale ? Relationship.BrotherInLaw : Relationship.SisterInLaw);
			return true;
		case Relationship.Sister:
		case Relationship.HalfSister:
			playerToRelative = Relationship.SisterInLaw;
			relativeToPlayer = (playerIsMale ? Relationship.BrotherInLaw : Relationship.SisterInLaw);
			return true;
		case Relationship.Son:
		case Relationship.StepSon:
			playerToRelative = Relationship.StepSon;
			relativeToPlayer = (playerIsMale ? Relationship.StepFather : Relationship.StepMother);
			return true;
		case Relationship.Daughter:
		case Relationship.StepDaughter:
			playerToRelative = Relationship.StepDaughter;
			relativeToPlayer = (playerIsMale ? Relationship.StepFather : Relationship.StepMother);
			return true;
		default:
			playerToRelative = Relationship.Brother;
			relativeToPlayer = Relationship.Brother;
			return false;
		}
	}
}
