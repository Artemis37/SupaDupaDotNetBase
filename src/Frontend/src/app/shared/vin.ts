// Characters allowed by the Manufacturer service's VIN rule: ^[A-HJ-NPR-Z0-9]{17}$
const VIN_CHARS = 'ABCDEFGHJKLMNPRSTUVWXYZ0123456789';

export function randomVin(): string {
  let vin = '';
  for (let i = 0; i < 17; i++) {
    vin += VIN_CHARS[Math.floor(Math.random() * VIN_CHARS.length)];
  }
  return vin;
}
