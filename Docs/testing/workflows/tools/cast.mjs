// The people of the walkthrough. Every number is in the test range the sign-in tests use; none is real.
export const PEOPLE = {
  asha: { phone: "9999900011", is: "a customer" },
  ravi: { phone: "9999900021", is: "owner of Sri Balaji Electricals, a shop customers visit" },
  meena: { phone: "9999900022", is: "owner of Meena Home Plumbing, who works at the customer's place" },
  imran: { phone: "9999900023", is: "owner of City Bike Rentals" },
  lakshmi: { phone: "9999900024", is: "owner of Green Nest PG" },
  nisha: { phone: "9999900025", is: "owner of Nisha Tailors, asked for more information (for the Android app)" },
  farid: { phone: "9999900026", is: "owner of Farid Mobile Care, refused (for the Android app)" },
  suresh: { phone: "9999900027", is: "owner of Sagar Book Centre, which was listed before he came" },
  divya: { phone: "9999900012", is: "a customer on the Android app" },
  kavya: { phone: "9999900031", is: "staff, a moderator" },
  arjun: { phone: "9999900032", is: "staff, a platform admin" },
};

export const SHOPS = {
  ravi: {
    name: "Sri Balaji Electricals",
    phone: "9845012345",
    main: ["fan", "Fans"],
    also: [["switch", "Switches, sockets & wiring"], ["cables", "Cables & wires"]],
    description: "Fans, switches, wires and lights. Havells, Crompton and Anchor dealer since 1998.",
    // A name nobody can register (RFC 2606): the walkthrough never opens it.
    website: "https://sribalaji.example/shop",
    note: "The shop is next to the Jayanagar 4th Block bus stand.",
  },
  meena: {
    name: "Meena Home Plumbing",
    phone: "9845022345",
    main: ["plumb", "Plumbing"],
    also: [],
    description: "Tap, pipe and motor repairs at your home. Same-day visits in south Bengaluru.",
    note: "I work from home and visit customers.",
    hasNoShop: true,
  },
  imran: {
    name: "City Bike Rentals",
    phone: "9845032345",
    main: ["rent", "Self-drive rentals"],
    also: [],
    description: "Scooters and bikes on rent by the day or the month.",
    note: "",
  },
  nisha: {
    name: "Nisha Tailors",
    phone: "9845052345",
    main: ["tailor", "Tailoring & stitching"],
    also: [],
    description: "Blouse stitching, alterations and school uniforms.",
    note: "",
  },
  farid: {
    name: "Farid Mobile Care",
    phone: "9845062345",
    main: ["mobile", "Mobile phone repair"],
    also: [],
    description: "Screen and battery replacement while you wait.",
    note: "",
  },
  lakshmi: {
    name: "Green Nest PG",
    phone: "9845042345",
    main: ["pg", "PG, hostels & co-living"],
    also: [],
    description: "PG for working women near Jayanagar metro. Food included.",
    note: "",
  },
};
