namespace tShader.Core.Graph
{
	// P2b: the value types a port can carry. Dynamic means "as wide as the widest connected Dynamic input of the same node"
	// (an unconnected one counts as Float); the type checker and the emitter resolve it per node.
	public enum PortType
	{
		Float,
		Vec2,
		Vec3,
		Vec4,
		Dynamic
	}

	// Connection rules live here, not in the editor, so P4a wire snapping and the generator give the same answer.
	public static class PortRules
	{
		public static int Components(PortType type)
		{
			switch (type) {
				case PortType.Vec2:
					return 2;
				case PortType.Vec3:
					return 3;
				case PortType.Vec4:
					return 4;
				default:
					return 1;
			}
		}

		public static PortType Widest(PortType a, PortType b)
		{
			return Components(b) > Components(a) ? b : a;
		}

		// A scalar splats to any width, a wider vector truncates to a narrower one (extra channels dropped),
		// and a narrower vector cannot feed a wider port: that needs a Combine node, which the MVP does not have.
		public static bool CanConnect(PortType source, PortType target)
		{
			if (target == PortType.Dynamic)
				return true;
			int have = Components(source);
			return have == 1 || have >= Components(target);
		}
	}
}
