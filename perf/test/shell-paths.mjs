// Paths for the bash the script tests spawn (ST-034).

/** A path bash takes: Git Bash on Windows takes D:/..., and backslashes would reach `dirname`. */
export function toShellPath(filePath) {
  return filePath.replaceAll("\\", "/");
}
