using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Edit mode tests for the combat damage math in MonsterItem and CombatPanel.
/// Run from Window > General > Test Runner > EditMode.
///
/// This file lives in an "Editor" folder with no .asmdef so that it can see the game code in Assembly-CSharp.
/// </summary>
public class CombatDamageTests
{
	const int HEALTH = 6;

	readonly List<GameObject> spawned = new List<GameObject>();
	MonsterItem[] items;
	CombatPanel panel;

	[SetUp]
	public void SetUp()
	{
		//MonsterItem.Apply() looks for a MonsterManager when stunning
		var manager = New( "MonsterManager" ).AddComponent<MonsterManager>();
		manager.buttonAttach = New( "ButtonAttach" ).transform;

		items = new MonsterItem[3];
		for ( int i = 0; i < 3; i++ )
		{
			items[i] = New( "MonsterItem" + i ).AddComponent<MonsterItem>();
			items[i].cg = New( "Canvas" ).AddComponent<CanvasGroup>();
			items[i].healthText = NewText();
			items[i].shieldText = NewText();
			items[i].sorcText = NewText();
		}

		panel = New( "CombatPanel" ).AddComponent<CombatPanel>();
		panel.monsterItems = items;
		panel.damageText = NewText();
	}

	[TearDown]
	public void TearDown()
	{
		foreach ( var go in spawned )
			Object.DestroyImmediate( go );
		spawned.Clear();
	}

	#region Helpers

	GameObject New( string name )
	{
		var go = new GameObject( name );
		spawned.Add( go );
		return go;
	}

	Text NewText()
	{
		return New( "Text" ).AddComponent<Text>();
	}

	static Monster NewMonster( int count = 3, int health = HEALTH, int armor = 0, int sorcery = 0 )
	{
		return new Monster()
		{
			count = count,
			health = health,
			shieldValue = armor,
			sorceryValue = sorcery,
			currentHealth = new int[3] { health, health, health }
		};
	}

	//Same as the part of CombatPanel.Show() that loads the group into the combat screen
	void Open( Monster m )
	{
		foreach ( var item in items )
			item.Hide();
		for ( int i = 0; i < m.count; i++ )
			items[i].Show( m, i );
		SetPanelField( "monster", m );
		SetPanelField( "damage", 0 );
	}

	void SetPanelField( string name, object value )
	{
		typeof( CombatPanel ).GetField( name, BindingFlags.NonPublic | BindingFlags.Instance ).SetValue( panel, value );
	}

	//Turns on modifier buttons and then presses "+" hits times, the same way the player does
	void Attack( int hits, params string[] modifiers )
	{
		foreach ( var name in modifiers )
			SetPanelField( name.ToLower() + "Selected", true );
		for ( int i = 0; i < hits; i++ )
			panel.OnAdd();
	}

	//Same as the MonsterItem part of CombatPanel.OnApply()
	void Apply( Monster m, bool stun = false )
	{
		for ( int i = 0; i < m.count; i++ )
			items[i].Apply( stun );
		foreach ( var name in new[] { "pierce", "lethal", "stun", "smite", "sunder", "cleave" } )
			SetPanelField( name + "Selected", false );
	}

	bool[] Dead( Monster m )
	{
		return items.Take( m.count ).Select( x => x.isDead ).ToArray();
	}

	#endregion

	#region Damage, armor and sorcery

	[Test]
	public void Damage_SpillsOverToNextMonster()
	{
		var m = NewMonster();
		Open( m );
		Attack( HEALTH + 2 );

		Assert.AreEqual( new[] { true, false, false }, Dead( m ) );
		Apply( m );
		Assert.AreEqual( new[] { 0, 4, 6 }, m.currentHealth );
	}

	[Test]
	public void ArmorAndSorcery_AbsorbHitsOnEachMonster()
	{
		var m = NewMonster( armor: 2, sorcery: 1 );
		Open( m );
		Attack( HEALTH + 3 + 4 ); //kill the first, then 2 armor + 1 sorcery + 1 health on the second
		Apply( m );

		Assert.AreEqual( new[] { 0, 5, 6 }, m.currentHealth );
	}

	[Test]
	public void Pierce_IgnoresArmorOnly()
	{
		var m = NewMonster( count: 1, armor: 2, sorcery: 1 );
		Open( m );
		Attack( 4, "Pierce" );
		Apply( m );

		Assert.AreEqual( HEALTH - 3, m.currentHealth[0] );
	}

	[Test]
	public void Smite_IgnoresSorceryOnly()
	{
		var m = NewMonster( count: 1, armor: 2, sorcery: 1 );
		Open( m );
		Attack( 4, "Smite" );
		Apply( m );

		Assert.AreEqual( HEALTH - 2, m.currentHealth[0] );
	}

	[Test]
	public void ImmuneMonster_IgnoresModifier()
	{
		var m = NewMonster( count: 1, armor: 2 );
		m.immunePierce = true;
		Open( m );
		Attack( 4, "Pierce" );
		Apply( m );

		Assert.AreEqual( HEALTH - 2, m.currentHealth[0] );
	}

	[Test]
	public void Cleave_AppliesFullHitsToEveryMonster()
	{
		var m = NewMonster();
		Open( m );
		Attack( 4, "Cleave" );
		Apply( m );

		Assert.AreEqual( new[] { 2, 2, 2 }, m.currentHealth );
	}

	#endregion

	#region Sunder

	[Test]
	public void Sunder_RemovesOneArmorFromTheFirstMonsterOnly()
	{
		var m = NewMonster( armor: 2 );
		Open( m );
		Attack( 3, "Sunder" );
		Apply( m );

		Assert.AreEqual( new[] { 1, 0, 0 }, m.currentSunder );
		Assert.AreEqual( HEALTH - 2, m.currentHealth[0] );
	}

	[Test]
	public void Sunder_CarriesToNextMonsterWhenFirstDies()
	{
		var m = NewMonster( armor: 2 );
		Open( m );
		Attack( HEALTH + 1 + 2, "Sunder" );
		Apply( m );

		Assert.AreEqual( new[] { 1, 1, 0 }, m.currentSunder );
		Assert.AreEqual( new[] { 0, HEALTH - 1, HEALTH }, m.currentHealth );
	}

	[Test]
	public void Sunder_WithCleaveRemovesArmorFromEveryMonster()
	{
		var m = NewMonster( armor: 2 );
		Open( m );
		Attack( 3, "Sunder", "Cleave" );
		Apply( m );

		Assert.AreEqual( new[] { 1, 1, 1 }, m.currentSunder );
	}

	[Test]
	public void Sunder_IsNotAppliedAgainToADeadMonster()
	{
		var other = NewMonster( armor: 2 );
		var m = NewMonster( armor: 2 );
		m.currentHealth[0] = 0;

		Open( other );
		Attack( 1, "Sunder" );
		Open( m );
		Apply( m );

		Assert.AreEqual( new[] { 0, 0, 0 }, m.currentSunder );
	}

	#endregion

	#region Lethal

	[Test]
	public void Lethal_KillsAtHalfHealth()
	{
		var m = NewMonster( count: 1 );
		Open( m );
		Attack( HEALTH / 2, "Lethal" );

		Assert.IsTrue( items[0].isDead );
	}

	[Test]
	public void Lethal_DoesNotKillAboveHalfHealth()
	{
		var m = NewMonster( count: 1 );
		Open( m );
		Attack( HEALTH / 2 - 1, "Lethal" );
		Apply( m );

		Assert.IsFalse( items[0].isDead );
		Assert.AreEqual( HEALTH - 2, m.currentHealth[0] );
	}

	#endregion

	#region Dead monsters stay dead

	static readonly string[] Modifiers = { "None", "Pierce", "Smite", "Sunder", "Cleave", "Lethal" };

	[TestCaseSource( nameof( Modifiers ) )]
	public void KilledMonster_IsStillDeadWhenCombatIsReopened( string modifier )
	{
		var m = NewMonster( armor: 1, sorcery: 1 );
		Open( m );
		if ( modifier != "None" )
			Attack( 0, modifier );
		while ( !items[0].isDead )
			panel.OnAdd();
		Apply( m );

		Assert.AreEqual( 0, m.currentHealth[0], "health saved for the killed monster" );
		Open( m );
		Assert.IsTrue( items[0].isDead );
		Assert.AreEqual( m.count - (modifier == "Cleave" ? 3 : 1), m.ActiveMonsterCount );
	}

	[Test]
	public void DeadMonster_IsNotRevivedAfterAnotherGroupWasShown()
	{
		var m = NewMonster();
		m.currentHealth[0] = 0;
		var other = NewMonster();

		Open( other ); //leaves the other group's numbers behind in the combat screen
		Open( m );
		Attack( 2 );
		Apply( m );

		Assert.AreEqual( new[] { 0, 4, 6 }, m.currentHealth );
	}

	[Test]
	public void DeadMonster_ShowsZeroHealthAfterAnotherGroupWasShown()
	{
		var m = NewMonster();
		m.currentHealth[0] = 0;

		Open( NewMonster() );
		Open( m );

		Assert.AreEqual( "0/" + HEALTH, items[0].healthText.text );
	}

	#endregion

	#region Stun

	[Test]
	public void Stun_StunsTheGroupUnlessImmune()
	{
		var m = NewMonster();
		var immune = NewMonster();
		immune.immuneStun = true;

		Open( m );
		Apply( m, stun: true );
		Open( immune );
		Apply( immune, stun: true );

		Assert.IsTrue( m.isStunned );
		Assert.IsFalse( immune.isStunned );
	}

	#endregion
}
