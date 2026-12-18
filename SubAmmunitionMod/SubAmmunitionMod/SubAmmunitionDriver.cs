using System;
using UnityEngine;

namespace SubAmmunitionMod;

internal sealed class SubAmmunitionDriver : MonoBehaviour
{
	private void FixedUpdate()
	{
		try
		{
			SubAmmunitionController.TickAll();
		}
		catch (Exception ex)
		{
			SubAmmunitionDebug.Key("SubAmmunitionDriver.FixedUpdate threw: " + ex);
		}
	}
}
