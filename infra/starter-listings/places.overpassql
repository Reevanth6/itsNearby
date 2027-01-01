[out:json][timeout:240][maxsize:536870912];
(
  nwr["name"]["shop"](12.83,77.45,13.14,77.78);
  nwr["name"]["craft"](12.83,77.45,13.14,77.78);
  nwr["name"]["amenity"](12.83,77.45,13.14,77.78);
  nwr["name"]["healthcare"](12.83,77.45,13.14,77.78);
  nwr["name"]["office"](12.83,77.45,13.14,77.78);
  nwr["name"]["leisure"~"fitness_centre|sports_centre|dance|swimming_pool"](12.83,77.45,13.14,77.78);
  nwr["name"]["tourism"~"hotel|guest_house|hostel"](12.83,77.45,13.14,77.78);
);
out tags center meta;
